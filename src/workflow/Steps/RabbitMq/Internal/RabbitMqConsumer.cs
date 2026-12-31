// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>Consumes the queue of one subscription and hands its messages to the trigger processor.</summary>
/// <param name="name">The name of the subscription.</param>
/// <param name="options">The options, read under <paramref name="name"/>.</param>
/// <param name="triggers">The trigger options, read under <paramref name="name"/>.</param>
/// <param name="stepOptions">The unkeyed step options, which say whether plain text is allowed.</param>
/// <param name="processor">Turns a message into a start or an event.</param>
/// <param name="connections">Looks up the connection.</param>
/// <param name="redactor">Takes the secrets of the connection out of what the broker says.</param>
/// <param name="connector">Opens the link, which is the consumer's own.</param>
/// <param name="time">Waits between two tries.</param>
/// <param name="logger">Receives the failures.</param>
/// <remarks>
/// <para>
/// A delivery is acknowledged when the processor accepted it, found it a duplicate or filtered it out, and dead lettered when it was rejected.
/// Until then it is unsettled: a consumer that stops leaves it in the queue.
/// </para>
/// <para>
/// While the processor holds because the store is away, further deliveries wait unsettled, so the consumer holds at most
/// <c>MaxConcurrency</c> of them and the broker sends no more. Nothing is rejected or requeued for it.
/// </para>
/// <para>
/// The processor repeats a failing message for minutes, and a store outage without limit. The broker has a delivery acknowledgement timeout,
/// 30 minutes by default, past which it takes the delivery back and ends the subscription.
/// </para>
/// <para>
/// A subscription that the broker ends, by a cancel, a closed channel or a lost connection, is given up with its dispatches and opened again.
/// What was unsettled comes again and is de-duplicated by the processor.
/// </para>
/// <para>
/// The consumer gives its subscription up in the same way when a delivery fails in a way nothing expected, such as a processor that throws or
/// an acknowledgement that fails: left unsettled on a subscription that stays, it would keep its prefetch slot.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class RabbitMqConsumer(
	string name,
	IOptionsMonitor<RabbitMqConsumerOptions> options,
	IOptionsMonitor<WorkflowTriggerOptions> triggers,
	IOptionsMonitor<RabbitMqStepOptions> stepOptions,
	IWorkflowTriggerProcessor processor,
	IConnectionSource connections,
	IConnectionRedactor redactor,
	RabbitMqConnector connector,
	TimeProvider time,
	ILogger<RabbitMqConsumer>? logger) : BackgroundService
{
	/// <summary>The step name the consumer asks its connection for.</summary>
	public const string STEP_NAME = RabbitMqRegistration.STEP_PREFIX + "Consume";

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A broker that cannot be used is tried again and does not stop the host.")]
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		RabbitMqConsumerOptions settings = options.Get(name);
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

				// A subscription that lasted starts over; one that fails or is ended at once waits longer each time
				if (time.GetElapsedTime(started) > backoff.MaxDelay)
				{
					delay = backoff.InitialDelay;
				}

				await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);
				delay = Next(delay, backoff);
			}
		}
	}

	// Subscribes and stays until the broker ends the subscription or the host stops; the dispatches end first, then the subscription, then the link
	private async Task ConsumeAsync(
		ConnectionDefinition connection, RabbitMqConsumerOptions settings, List<string> secretForms, CancellationToken stoppingToken)
	{
		bool allowPlaintext = stepOptions.Get(Options.DefaultName).AllowPlaintext;
		IRabbitMqLink link = await connector.OpenAsync(connection, allowPlaintext, secretForms, stoppingToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable linkScope = link.ConfigureAwait(false);

		ushort prefetch = (ushort)Math.Clamp(triggers.Get(name).MaxConcurrency, 1, ushort.MaxValue);
		using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
		ConcurrentDictionary<Task, bool> running = new();
		TaskCompletionSource<string> gaveUp = new(TaskCreationOptions.RunContinuationsAsynchronously);
		IRabbitMqSubscription subscription = await link.SubscribeAsync(
			settings.Queue,
			prefetch,
			(subscribed, delivery) => Track(running, HandleAsync(link, subscribed, delivery, connection, secretForms, gaveUp, ended.Token)),
			stoppingToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable subscriptionScope = subscription.ConfigureAwait(false);

		try
		{
			Task<string> over = await Task.WhenAny(subscription.Closed, gaveUp.Task).WaitAsync(stoppingToken).ConfigureAwait(false);
			string reason = await over.ConfigureAwait(false);
			throw new InvalidOperationException(over == gaveUp.Task ? reason : $"The broker ended the subscription: {reason}");
		}
		finally
		{
			await ended.CancelAsync().ConfigureAwait(false);
			await Task.WhenAll(running.Keys).ConfigureAwait(false);
		}
	}

	private static Task Track(ConcurrentDictionary<Task, bool> running, Task handling)
	{
		_ = running.TryAdd(handling, true);
		_ = handling.ContinueWith(
			static (done, state) => ((ConcurrentDictionary<Task, bool>)state!).TryRemove(done, out _),
			running,
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
		return handling;
	}

	// Never throws: what cannot be settled goes back to the broker with the subscription
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The client must not see a failure of the handler.")]
	private async Task HandleAsync(
		IRabbitMqLink link, IRabbitMqSubscription subscription, RabbitMqDelivery delivery,
		ConnectionDefinition connection, List<string> secretForms, TaskCompletionSource<string> gaveUp, CancellationToken stoppingToken)
	{
		try
		{
			await processor.WaitWhileHoldingAsync(name, stoppingToken).ConfigureAwait(false);
			WorkflowTriggerResult result = await processor.ProcessAsync(name, delivery.Message, stoppingToken).ConfigureAwait(false);
			switch (result.Outcome)
			{
				case WorkflowTriggerOutcome.Accepted or WorkflowTriggerOutcome.Duplicate or WorkflowTriggerOutcome.Filtered:
					await subscription.AcknowledgeAsync(delivery.Tag, stoppingToken).ConfigureAwait(false);
					break;

				case WorkflowTriggerOutcome.Rejected when options.Get(name).UseBrokerDeadLettering:
					await subscription.RejectAsync(delivery.Tag, stoppingToken).ConfigureAwait(false);
					break;

				case WorkflowTriggerOutcome.Rejected:
					await DeadLetterAsync(link, delivery, result.Reason ?? "rejected", connection, secretForms, stoppingToken).ConfigureAwait(false);
					await subscription.AcknowledgeAsync(delivery.Tag, stoppingToken).ConfigureAwait(false);
					break;
			}
		}
		catch (Exception) when (stoppingToken.IsCancellationRequested)
		{
			// The host stops or the subscription ended: the delivery stays unsettled.
		}
		catch (Exception exception)
		{
			await LogAsync(exception, connection, secretForms).ConfigureAwait(false);

			// The next subscription waits its turn like any other, so a delivery that fails every time does not spin
			_ = gaveUp.TrySetResult("The consumer gave up the subscription, so that the broker takes back what could not be settled.");
		}
	}

	// Returns when the broker confirmed the dead letter; throws when the link is lost or the host stops
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever kept the dead letter from being confirmed, it is tried again.")]
	private async Task DeadLetterAsync(
		IRabbitMqLink link, RabbitMqDelivery delivery, string reason,
		ConnectionDefinition connection, List<string> secretForms, CancellationToken stoppingToken)
	{
		string queue = options.Get(name).DeadLetterQueue!;
		WorkflowTriggerBackoff backoff = triggers.Get(name).Backoff;
		TimeSpan delay = backoff.InitialDelay;
		while (true)
		{
			try
			{
				await link.DeadLetterAsync(queue, delivery, reason, stoppingToken).ConfigureAwait(false);
				return;
			}
			catch (Exception exception) when (link.IsOpen && !stoppingToken.IsCancellationRequested)
			{
				await LogAsync(exception, connection, secretForms).ConfigureAwait(false);
				await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);
				delay = Next(delay, backoff);
			}
		}
	}

	// No cancellation token: a failure is logged also when the host stops.
	private async Task LogAsync(Exception exception, ConnectionDefinition? connection, List<string> secretForms)
	{
		StepFailureException failure = await RabbitMqFailure.CreateAsync(
			exception, redactor, connection, $"RabbitMq consumer '{name}' failed", secretForms).ConfigureAwait(false);
		logger?.LogException(failure.Message, failure);
	}

	private static TimeSpan Next(TimeSpan delay, WorkflowTriggerBackoff backoff) => delay < backoff.MaxDelay / 2 ? delay * 2 : backoff.MaxDelay;
}
