// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>Long polls the queue of one subscription and hands its messages to the trigger processor.</summary>
/// <param name="name">The name of the subscription.</param>
/// <param name="options">The options, read under <paramref name="name"/>.</param>
/// <param name="triggers">The trigger options, read under <paramref name="name"/>.</param>
/// <param name="stepOptions">The unkeyed step options, which say whether plain text is allowed.</param>
/// <param name="processor">Turns a message into a start or an event.</param>
/// <param name="connections">Looks up the connection.</param>
/// <param name="redactor">Takes the secrets of the connection out of what the service says.</param>
/// <param name="connector">Makes the client, which is the consumer's own.</param>
/// <param name="time">Waits between two tries and two extensions.</param>
/// <param name="logger">Receives the failures.</param>
/// <remarks>
/// <para>
/// A receive takes no more messages than the consumer has free slots, <c>MaxConcurrency</c> in all. A message is deleted when the processor
/// accepted it, found it a duplicate or filtered it out. A rejected message is sent to the dead letter queue with its reason and then deleted.
/// </para>
/// <para>
/// A rejected message whose dead letter is not confirmed stays in its queue. The consumer tries once for each receive, so it comes again after
/// the visibility timeout. A queue that refuses it for good, one with a smaller size limit for example, ends this through the redrive policy of
/// the source queue, which counts the receives, or without one through its retention period.
/// </para>
/// <para>
/// While a message is in its dispatch, which can take minutes when it fails or the store is away, its visibility is extended at half of
/// <see cref="SqsConsumerOptions.VisibilityTimeout"/>, never beyond 12 hours from its receive, which is the most the service allows. Past that,
/// the service gives the message out again and counts another receive, which a redrive policy of the queue acts on. While the processor holds,
/// nothing further is received.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class SqsConsumer(
	string name,
	IOptionsMonitor<SqsConsumerOptions> options,
	IOptionsMonitor<WorkflowTriggerOptions> triggers,
	IOptionsMonitor<SqsStepOptions> stepOptions,
	IWorkflowTriggerProcessor processor,
	IConnectionSource connections,
	IConnectionRedactor redactor,
	SqsConnector connector,
	TimeProvider time,
	ILogger<SqsConsumer>? logger) : BackgroundService
{
	/// <summary>The step name the consumer asks its connection for.</summary>
	public const string STEP_NAME = SqsRegistration.STEP_PREFIX + "Consume";

	// The most messages one receive can take
	private const int BATCH = 10;

	private static readonly TimeSpan _maxInvisible = TimeSpan.FromHours(12);

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A service that cannot be used is tried again and does not stop the host.")]
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		SqsConsumerOptions settings = options.Get(name);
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
				await ConsumeAsync(connection, settings, secretForms, stoppingToken).ConfigureAwait(false);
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

	// Receives until a call fails or the host stops; the dispatches end first, then the client
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed",
		Justification = "Every dispatch is awaited before the semaphore and the client are disposed.")]
	private async Task ConsumeAsync(
		ConnectionDefinition connection, SqsConsumerOptions settings, List<string> secretForms, CancellationToken stoppingToken)
	{
		bool allowPlaintext = stepOptions.Get(Options.DefaultName).AllowPlaintext;
		using ISqsLink link = await connector.OpenAsync(connection, allowPlaintext, secretForms, stoppingToken).ConfigureAwait(false);
		string queueUrl = await link.GetQueueUrlAsync(settings.Queue, stoppingToken).ConfigureAwait(false);

		using SemaphoreSlim slots = new(Math.Max(1, triggers.Get(name).MaxConcurrency));
		using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
		ConcurrentDictionary<Task, bool> running = new();
		try
		{
			while (true)
			{
				await slots.WaitAsync(stoppingToken).ConfigureAwait(false);
				int free = 1;
				while (free < BATCH && await slots.WaitAsync(TimeSpan.Zero, stoppingToken).ConfigureAwait(false))
				{
					free++;
				}

				await processor.WaitWhileHoldingAsync(name, stoppingToken).ConfigureAwait(false);

				// Taken before the call, so that the 12 hours are never counted from later than the service counts them
				long received = time.GetTimestamp();
				IReadOnlyList<SqsDelivery> deliveries = await link
					.ReceiveAsync(queueUrl, free, settings.VisibilityTimeout, stoppingToken).ConfigureAwait(false);
				if (deliveries.Count < free)
				{
					_ = slots.Release(free - deliveries.Count);
				}

				foreach (SqsDelivery delivery in deliveries)
				{
					Delivery held = new(
						link, queueUrl, settings.DeadLetterQueue, delivery, received, settings.VisibilityTimeout, connection, secretForms);
					Track(running, HandleAsync(held, slots, ended.Token));
				}
			}
		}
		finally
		{
			await ended.CancelAsync().ConfigureAwait(false);
			await Task.WhenAll(running.Keys).ConfigureAwait(false);
		}
	}

	private static void Track(ConcurrentDictionary<Task, bool> running, Task handling)
	{
		_ = running.TryAdd(handling, true);
		_ = handling.ContinueWith(
			static (done, state) => ((ConcurrentDictionary<Task, bool>)state!).TryRemove(done, out _),
			running,
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	// Never throws: what cannot be settled stays in the queue
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One message that fails must not end the consumer.")]
	private async Task HandleAsync(Delivery held, SemaphoreSlim slots, CancellationToken stoppingToken)
	{
		try
		{
			WorkflowTriggerResult result;
			using (CancellationTokenSource dispatched = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
			{
				Task keeping = KeepInvisibleAsync(held, dispatched.Token);
				try
				{
					await processor.WaitWhileHoldingAsync(name, stoppingToken).ConfigureAwait(false);
					result = await processor.ProcessAsync(name, held.Received.Message, stoppingToken).ConfigureAwait(false);
				}
				finally
				{
					// No extension is under way when the message is settled
					await dispatched.CancelAsync().ConfigureAwait(false);
					await keeping.ConfigureAwait(false);
				}
			}

			// A dead letter that is not confirmed leaves the message in the queue, so it is not deleted
			if (result.Outcome != WorkflowTriggerOutcome.Rejected || await DeadLetterAsync(held, result.Reason ?? "rejected", stoppingToken).ConfigureAwait(false))
			{
				await held.Link.DeleteAsync(held.QueueUrl, held.Received.ReceiptHandle, stoppingToken).ConfigureAwait(false);
			}
		}
		catch (Exception) when (stoppingToken.IsCancellationRequested)
		{
			// The host stops or the receive ended: the message stays in the queue
		}
		catch (Exception exception)
		{
			await LogAsync(exception, held.Connection, held.SecretForms).ConfigureAwait(false);
		}
		finally
		{
			_ = slots.Release();
		}
	}

	// One try for each receive: what the queue refuses now is tried again when the service gives the message out again
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever kept the dead letter from being stored, the message stays.")]
	private async Task<bool> DeadLetterAsync(Delivery held, string reason, CancellationToken cancellationToken)
	{
		try
		{
			string queueUrl = await held.Link.GetQueueUrlAsync(held.DeadLetterQueue, cancellationToken).ConfigureAwait(false);
			await held.Link.DeadLetterAsync(queueUrl, held.Received, reason, cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			StepFailureException failure = await SqsFailure.CreateAsync(
				exception, redactor, held.Connection,
				$"SQS consumer '{name}' could not send a rejected message to '{held.DeadLetterQueue}', so it stays in its queue", held.SecretForms)
				.ConfigureAwait(false);
			logger?.LogException(failure.Message, failure);
			return false;
		}
	}

	// Never throws. An extension that fails is tried again at the next half of the visibility
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed extension must not end the dispatch.")]
	private async Task KeepInvisibleAsync(Delivery held, CancellationToken cancellationToken)
	{
		try
		{
			while (true)
			{
				await Task.Delay(held.Visibility / 2, time, cancellationToken).ConfigureAwait(false);

				TimeSpan left = _maxInvisible - time.GetElapsedTime(held.ReceivedAt);
				TimeSpan extension = TimeSpan.FromSeconds(Math.Floor(Math.Min(held.Visibility.TotalSeconds, left.TotalSeconds)));
				try
				{
					if (extension > TimeSpan.Zero)
					{
						await held.Link.ChangeVisibilityAsync(held.QueueUrl, held.Received.ReceiptHandle, extension, cancellationToken)
							.ConfigureAwait(false);
					}
				}
				catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
				{
					await LogAsync(exception, held.Connection, held.SecretForms).ConfigureAwait(false);
					continue;
				}

				if (extension < held.Visibility)
				{
					if (logger is not null)
					{
						LogCeiling(logger, name, held.Received.Message.MessageId?.ReplaceLineEndings(" "));
					}

					return;
				}
			}
		}
		catch (Exception) when (cancellationToken.IsCancellationRequested)
		{
			// The dispatch ended
		}
	}

	// No cancellation token: a failure is logged also when the host stops.
	private async Task LogAsync(Exception exception, ConnectionDefinition? connection, List<string> secretForms)
	{
		StepFailureException failure = await SqsFailure.CreateAsync(
			exception, redactor, connection, $"SQS consumer '{name}' failed", secretForms).ConfigureAwait(false);
		logger?.LogException(failure.Message, failure);
	}

	[LoggerMessage(
		Level = LogLevel.Warning,
		Message = "SQS consumer '{Subscription}' cannot keep message '{MessageId}' invisible beyond 12 hours; the service will give it out again.")]
	private static partial void LogCeiling(ILogger logger, string subscription, string? messageId);

	// Not a record: its text would hold the secrets
	private sealed class Delivery(
		ISqsLink link, string queueUrl, string deadLetterQueue, SqsDelivery received, long receivedAt, TimeSpan visibility,
		ConnectionDefinition connection, List<string> secretForms)
	{
		public ISqsLink Link { get; } = link;

		public string QueueUrl { get; } = queueUrl;

		public string DeadLetterQueue { get; } = deadLetterQueue;

		public SqsDelivery Received { get; } = received;

		public long ReceivedAt { get; } = receivedAt;

		public TimeSpan Visibility { get; } = visibility;

		public ConnectionDefinition Connection { get; } = connection;

		public List<string> SecretForms { get; } = secretForms;
	}
}
