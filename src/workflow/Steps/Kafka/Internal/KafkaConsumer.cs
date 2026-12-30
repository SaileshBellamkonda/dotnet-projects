// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
/// <remarks>
/// <para>
/// At most <c>MaxConcurrency</c> records are dispatched at a time, those of one partition possibly out of order. The offset of a partition is
/// committed up to the first record that is not settled, so a consumer that stops reads again what it had not finished. A record that was
/// accepted, found a duplicate or filtered out is settled. A rejected record is not.
/// </para>
/// <para>
/// The client drops a member that does not poll within the maximum poll interval, so polling goes on while records are dispatched, with the
/// partitions paused when no more can be taken. A dispatch may therefore take as long as it needs.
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
	ILogger<KafkaConsumer>? logger) : BackgroundService
{
	/// <summary>The step name the consumer asks its connection for.</summary>
	public const string STEP_NAME = KafkaRegistration.STEP_PREFIX + "Consume";

	private const string CONTENT_TYPE_HEADER = "content-type";

	// How long one poll waits, which bounds how late a settled record is committed
	private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(100);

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
						() => Receive(subscription, settings.Topic, connection, secretForms, stoppingToken),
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
		IKafkaSubscription subscription, string topic, ConnectionDefinition connection, List<string> secretForms, CancellationToken stoppingToken)
	{
		int limit = triggers.Get(name).MaxConcurrency;
		KafkaOffsets offsets = new();
		List<(KafkaOffsets.Entry Entry, Task<bool> Dispatch)> running = [];
		using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
		try
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				Settle(running);
				Commit(subscription, offsets, connection, secretForms);
				subscription.SetPaused(running.Count >= limit);
				if (subscription.TakeError() is { } error)
				{
					Log(error, connection, secretForms);
				}

				KafkaRecord? record;
				try
				{
					record = subscription.Consume(_poll);
				}
				catch (KafkaException exception) when (!exception.Error.IsFatal)
				{
					Log(exception, connection, secretForms);
					continue;
				}

				if (record is null)
				{
					continue;
				}

				if (running.Count >= limit)
				{
					// A partition that was assigned a moment ago is not paused yet
					subscription.Rewind(record);
					continue;
				}

				WorkflowTriggerMessage message = Message(subscription, topic, record);
				running.Add((
					offsets.Add(record.Partition, record.Offset),
					Task.Run(() => DispatchAsync(message, ended.Token), CancellationToken.None)));
			}
		}
		finally
		{
			ended.Cancel();
			Task<bool>[] dispatches = [.. running.Select(static run => run.Dispatch)];
			_ = Task.WhenAny(Task.WhenAll(dispatches)).GetAwaiter().GetResult();
			foreach ((KafkaOffsets.Entry entry, Task<bool> dispatch) in running)
			{
				entry.Settled = dispatch is { IsCompletedSuccessfully: true, Result: true };
			}

			Commit(subscription, offsets, connection, secretForms);
		}
	}

	// Takes the finished dispatches out; one that threw ends the receive, so that its record is read again
	private static void Settle(List<(KafkaOffsets.Entry Entry, Task<bool> Dispatch)> running)
	{
		for (int index = running.Count - 1; index >= 0; index--)
		{
			(KafkaOffsets.Entry entry, Task<bool> dispatch) = running[index];
			if (dispatch.IsCompleted)
			{
				entry.Settled = dispatch.GetAwaiter().GetResult();
				running.RemoveAt(index);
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

	// Says whether the record is settled; a cancelled dispatch leaves it unsettled
	private async Task<bool> DispatchAsync(WorkflowTriggerMessage message, CancellationToken cancellationToken)
	{
		WorkflowTriggerResult result = await processor.ProcessAsync(name, message, cancellationToken).ConfigureAwait(false);
		return result.Outcome is WorkflowTriggerOutcome.Accepted or WorkflowTriggerOutcome.Duplicate or WorkflowTriggerOutcome.Filtered;
	}

	private static WorkflowTriggerMessage Message(IKafkaSubscription subscription, string topic, KafkaRecord record)
	{
		string? id = record.Headers.GetValueOrDefault(KafkaClientLink.MESSAGE_ID_HEADER);
		return new WorkflowTriggerMessage(
			string.IsNullOrWhiteSpace(id)
				? string.Create(CultureInfo.InvariantCulture, $"{subscription.ReadIdScope()}:{topic}-{record.Partition}-{record.Offset}")
				: id,
			record.Key,
			record.Headers.GetValueOrDefault(CONTENT_TYPE_HEADER),
			record.Value,
			record.Headers,
			record.Timestamp);
	}

	private void Log(Exception exception, ConnectionDefinition connection, List<string> secretForms)
		=> LogAsync(exception, connection, secretForms).GetAwaiter().GetResult();

	private async Task LogAsync(Exception exception, ConnectionDefinition? connection, List<string> secretForms)
	{
		StepFailureException failure = await KafkaFailure.CreateAsync(
			exception, redactor, connection, $"Kafka consumer '{name}' failed", secretForms).ConfigureAwait(false);
		logger?.LogException(failure.Message, failure);
	}
}
