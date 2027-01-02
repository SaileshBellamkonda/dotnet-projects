// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text;

using Confluent.Kafka;

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>Consumes the topic of one configured consumer and hands its records to the trigger processor.</summary>
/// <param name="name">The name of the subscription.</param>
/// <param name="options">The options, read under <paramref name="name"/>.</param>
/// <param name="triggers">The trigger options, read under <paramref name="name"/>.</param>
/// <param name="stepOptions">The unkeyed step options, which say whether plain text is allowed.</param>
/// <param name="processor">Turns a message into a start or an event.</param>
/// <param name="connections">Looks up the connection.</param>
/// <param name="redactor">Takes the secrets of the connection out of what the cluster says.</param>
/// <param name="connector">Joins the group.</param>
/// <param name="time">Waits between two tries.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">The meter factory of the host.</param>
/// <remarks>
/// <para>
/// At most <c>MaxConcurrency</c> records are dispatched at a time, those of one partition possibly out of order. The offset of a partition is
/// committed up to the first record that is not settled, so a consumer that stops reads again what it had not finished. A record that was
/// accepted, found a duplicate or filtered out is settled. A rejected record is settled once it is written, with the reason in the header
/// <c>goldbull-dead-letter-reason</c>, to the dead letter topic. Without one its partition stops: nothing more of it is dispatched, and it is
/// counted in <c>step.kafka.stopped_partitions</c>, until the consumer starts again or the group gives the partition out anew. The same
/// happens when the dead letter topic refuses the record for good, one too large for it for example. A write that failed for another reason
/// is tried again.
/// </para>
/// <para>
/// While the processor holds because the store is away, the partitions are paused. What is under way for a partition that the group takes
/// away is not committed.
/// </para>
/// <para>
/// The client drops a member that does not poll within the maximum poll interval, so polling goes on while records are dispatched. A consumer
/// that stays full for a second pauses its partitions and keeps polling, so a dispatch may take as long as it needs. A shorter wait for room
/// ends as soon as a dispatch does.
/// </para>
/// <para>
/// The id of a record is the header <c>goldbull-message-id</c>; without it, the id of the topic, or of the cluster where topics have none, with
/// the topic, partition and offset.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class KafkaConsumer(
	string name,
	IOptionsMonitor<KafkaConsumerOptions> options,
	IOptionsMonitor<WorkflowTriggerOptions> triggers,
	IOptionsMonitor<KafkaStepOptions> stepOptions,
	IWorkflowTriggerProcessor processor,
	IConnectionSource connections,
	IConnectionRedactor redactor,
	KafkaConnector connector,
	TimeProvider time,
	ILogger<KafkaConsumer>? logger,
	IMeterFactory? meterFactory) : BackgroundService
{
	/// <summary>The step name the consumer asks its connection for.</summary>
	public const string STEP_NAME = KafkaRegistration.STEP_PREFIX + "Consume";

	private const string CONTENT_TYPE_HEADER = "content-type";
	private const string REASON_HEADER = "goldbull-dead-letter-reason";

	// How long one poll waits, which bounds how late a settled record is committed
	private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(100);

	private readonly Counter<long> _stoppedPartitions =
		(meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance)
		.CreateCounter<long>("step.kafka.stopped_partitions");

	// How long a full consumer only waits for room. A pause makes the client drop what it fetched ahead and fetch it again after the resume,
	// which costs far more than a dispatch that ends soon
	private static readonly TimeSpan _pauseAfter = TimeSpan.FromSeconds(1);

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A cluster that cannot be used is tried again and does not stop the host.")]
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		KafkaConsumerOptions settings = options.Get(name);
		WorkflowTriggerBackoff backoff = triggers.Get(name).Backoff;
		TimeSpan delay = backoff.InitialDelay;

		while (!stoppingToken.IsCancellationRequested)
		{
			List<string> secretForms = [];
			ConnectionDefinition? connection = null;
			long started = time.GetTimestamp();
			try
			{
				connection = await connections.GetForStepAsync(settings.Connection, STEP_NAME, stoppingToken).ConfigureAwait(false);
				IKafkaSubscription subscription = await connector.SubscribeAsync(
					connection,
					stepOptions.Get(Options.DefaultName).AllowPlaintext,
					new KafkaSource(settings.Topic, settings.GroupId, settings.AutoOffsetReset),
					secretForms,
					stoppingToken).ConfigureAwait(false);
				using (subscription)
				{
					// The client blocks while it polls, so the loop has a thread of its own
					await Task.Factory.StartNew(
						() => Receive(subscription, settings, connection, secretForms, stoppingToken),
						CancellationToken.None,
						TaskCreationOptions.LongRunning,
						TaskScheduler.Default).ConfigureAwait(false);
				}
			}
			catch (Exception) when (stoppingToken.IsCancellationRequested)
			{
				return;
			}
			catch (Exception exception)
			{
				await LogAsync(exception, connection, secretForms).ConfigureAwait(false);

				// A receive that lasted starts over; one that fails at once waits longer each time
				if (time.GetElapsedTime(started) > backoff.MaxDelay)
				{
					delay = backoff.InitialDelay;
				}

				await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);
				delay = delay < backoff.MaxDelay / 2 ? delay * 2 : backoff.MaxDelay;
			}
		}
	}

	// Polls until the host stops or the subscription cannot go on. All use of the subscription and of the offsets is on this thread
	private void Receive(
		IKafkaSubscription subscription,
		KafkaConsumerOptions settings,
		ConnectionDefinition connection,
		List<string> secretForms,
		CancellationToken stoppingToken)
	{
		int limit = triggers.Get(name).MaxConcurrency;
		KafkaOffsets offsets = new();
		HashSet<int> stopped = [];
		List<Running> running = [];
		Task held = Task.CompletedTask;
		long? fullSince = null;
		long committed = time.GetTimestamp();
		using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
		try
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				Settle(running, offsets, stopped, settings.Topic);

				// A commit waits for the broker, so what settles in the time of one poll is committed together
				if (time.GetElapsedTime(committed) >= _poll)
				{
					Commit(subscription, offsets, connection, secretForms);
					committed = time.GetTimestamp();
				}

				if (held.IsCompleted)
				{
					held = processor.WaitWhileHoldingAsync(name, ended.Token);
				}

				if (held.IsCompleted && running.Count >= limit)
				{
					fullSince ??= time.GetTimestamp();
					if (time.GetElapsedTime(fullSince.Value) < _pauseAfter)
					{
						Wait(running, held, stoppingToken);
						continue;
					}
				}
				else
				{
					fullSince = null;
				}

				bool full = !held.IsCompleted || running.Count >= limit;
				subscription.SetPaused(full, stopped);
				if (subscription.TakeError() is { } error)
				{
					Log(error, connection, secretForms);
				}

				KafkaRecord? record;
				try
				{
					// While full the poll only keeps the membership alive; the wait below ends as soon as there is room
					record = subscription.Consume(full ? TimeSpan.Zero : _poll);
				}
				catch (KafkaException exception) when (!exception.Error.IsFatal)
				{
					Log(exception, connection, secretForms);
					continue;
				}

				// Whoever has a partition now reads it from the committed offset
				foreach (int partition in subscription.TakeRevoked())
				{
					offsets.Forget(partition);
					_ = stopped.Remove(partition);
				}

				if (record is null)
				{
					if (full)
					{
						Wait(running, held, stoppingToken);
					}

					continue;
				}

				// A partition that was assigned a moment ago is not paused yet
				if (full || stopped.Contains(record.Partition))
				{
					subscription.Rewind(record);
					continue;
				}

				WorkflowTriggerMessage message = Message(subscription, settings.Topic, record);
				running.Add(new Running(
					offsets.Add(record.Partition, record.Offset),
					record.Partition,
					Task.Run(() => DispatchAsync(message, record, settings.DeadLetterTopic, connection, ended.Token), CancellationToken.None)));
			}
		}
		finally
		{
			ended.Cancel();
			_ = Task.WhenAny(Task.WhenAll(running.Select(static run => run.Dispatch))).GetAwaiter().GetResult();
			foreach (Running run in running)
			{
				run.Entry.Settled = run.Dispatch is { IsCompletedSuccessfully: true, Result: null };
			}

			Commit(subscription, offsets, connection, secretForms);
		}
	}

	// Waits until a dispatch finishes or the hold ends, for no longer than one poll would
	private static void Wait(List<Running> running, Task held, CancellationToken stoppingToken)
	{
		Task[] awaited = [.. running.Select(static run => run.Dispatch)];
		_ = Task.WaitAny(held.IsCompleted ? awaited : [.. awaited, held], (int)_poll.TotalMilliseconds, stoppingToken);
	}

	// Takes the finished dispatches out; one that threw ends the receive, so that its record is read again
	private void Settle(List<Running> running, KafkaOffsets offsets, HashSet<int> stopped, string topic)
	{
		for (int index = running.Count - 1; index >= 0; index--)
		{
			Running run = running[index];
			if (!run.Dispatch.IsCompleted)
			{
				continue;
			}

			string? cause = run.Dispatch.GetAwaiter().GetResult();
			running.RemoveAt(index);
			if (cause is null)
			{
				run.Entry.Settled = true;
			}
			else if (offsets.Tracks(run.Partition, run.Entry) && stopped.Add(run.Partition))
			{
				_stoppedPartitions.Add(1, new TagList { { "subscription", name } });
				StepFailureException failure = new(
					$"Kafka consumer '{name}' stopped partition {run.Partition} of '{topic}' at offset {run.Entry.Offset}: {cause}.",
					failureDetails: null);
				logger?.LogException(failure.Message, failure);
			}
		}
	}

	// A commit that fails, for a partition that was taken away for example, leaves records to be read again
	private void Commit(IKafkaSubscription subscription, KafkaOffsets offsets, ConnectionDefinition connection, List<string> secretForms)
	{
		IReadOnlyCollection<(int Partition, long Offset)> moved = offsets.TakeCommittable();
		if (moved.Count == 0)
		{
			return;
		}

		try
		{
			subscription.Commit(moved);
		}
		catch (KafkaException exception)
		{
			Log(exception, connection, secretForms);
		}
	}

	// Returns null for a settled record, and for one that stops its partition why it does. A cancelled dispatch settles nothing
	private async Task<string?> DispatchAsync(
		WorkflowTriggerMessage message, KafkaRecord record, string deadLetterTopic, ConnectionDefinition connection,
		CancellationToken cancellationToken)
	{
		WorkflowTriggerResult result = await processor.ProcessAsync(name, message, cancellationToken).ConfigureAwait(false);
		if (result.Outcome is WorkflowTriggerOutcome.Accepted or WorkflowTriggerOutcome.Duplicate or WorkflowTriggerOutcome.Filtered)
		{
			return null;
		}

		string reason = result.Reason ?? "rejected";
		if (string.IsNullOrWhiteSpace(deadLetterTopic))
		{
			return $"the record was rejected ({reason}) and no DeadLetterTopic is set";
		}

		ErrorCode? refused = await DeadLetterAsync(record, deadLetterTopic, reason, connection, cancellationToken).ConfigureAwait(false);
		return refused is null
			? null
			: $"the record was rejected ({reason}) and the dead letter topic '{deadLetterTopic}' refuses it ({refused})";
	}

	// Writing the same record again cannot succeed for these. Any other failure may pass, so it is tried again
	private static bool IsRefusedForGood(ErrorCode code) => code is ErrorCode.MsgSizeTooLarge or ErrorCode.RecordListTooLarge
		or ErrorCode.InvalidRecord or ErrorCode.PolicyViolation or ErrorCode.TopicException or ErrorCode.TopicAuthorizationFailed;

	// Returns null when the cluster has persisted the dead letter, and only then may the record be committed; returns the code when the topic
	// refuses the record for good
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a failure says can quote a secret, so it is redacted.")]
	private async Task<ErrorCode?> DeadLetterAsync(
		KafkaRecord record, string topic, string reason, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		KafkaRecord dead = record with
		{
			Headers =
			[
				.. record.Headers.Where(static header => !string.Equals(header.Name, REASON_HEADER, StringComparison.Ordinal)),
				(REASON_HEADER, Encoding.UTF8.GetBytes(reason)),
			],
		};
		List<string> secretForms = [];
		try
		{
			IKafkaLink link = await connector.GetSharedAsync(
				connection, stepOptions.Get(Options.DefaultName).AllowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
			await link.ForwardAsync(topic, dead, cancellationToken).ConfigureAwait(false);
			return null;
		}
		catch (KafkaException exception) when (IsRefusedForGood(exception.Error.Code))
		{
			return exception.Error.Code;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			throw await KafkaFailure.CreateAsync(
				exception, redactor, connection, $"Kafka consumer '{name}' could not write a dead letter to '{topic}'", secretForms)
				.ConfigureAwait(false);
		}
	}

	private static WorkflowTriggerMessage Message(IKafkaSubscription subscription, string topic, KafkaRecord record)
	{
		// Of a repeated header the last one counts
		Dictionary<string, string> headers = new(StringComparer.Ordinal);
		foreach ((string header, byte[]? value) in record.Headers)
		{
			headers[header] = Encoding.UTF8.GetString(value ?? []);
		}

		string? id = headers.GetValueOrDefault(KafkaClientLink.MESSAGE_ID_HEADER);
		return new WorkflowTriggerMessage(
			string.IsNullOrWhiteSpace(id)
				? string.Create(CultureInfo.InvariantCulture, $"{subscription.ReadIdScope()}:{topic}-{record.Partition}-{record.Offset}")
				: id,
			record.Key is null ? null : Encoding.UTF8.GetString(record.Key),
			headers.GetValueOrDefault(CONTENT_TYPE_HEADER),
			record.Value ?? [],
			headers,
			record.Timestamp);
	}

	// A dispatch under way, the entry that its commit waits for and the partition of its record
	private sealed record Running(KafkaOffsets.Entry Entry, int Partition, Task<string?> Dispatch);

	private void Log(Exception exception, ConnectionDefinition connection, List<string> secretForms)
		=> LogAsync(exception, connection, secretForms).GetAwaiter().GetResult();

	// No cancellation token: a failure is logged also when the host stops.
	private async Task LogAsync(Exception exception, ConnectionDefinition? connection, List<string> secretForms)
	{
		StepFailureException failure = await KafkaFailure.CreateAsync(
			exception, redactor, connection, $"Kafka consumer '{name}' failed", secretForms).ConfigureAwait(false);
		logger?.LogException(failure.Message, failure);
	}
}
