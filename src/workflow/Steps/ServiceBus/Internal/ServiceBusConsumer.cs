// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>Consumes the queue or subscription of one configured consumer and hands its messages to the trigger processor.</summary>
/// <param name="name">The name of the subscription.</param>
/// <param name="options">The options, read under <paramref name="name"/>.</param>
/// <param name="triggers">The trigger options, read under <paramref name="name"/>.</param>
/// <param name="stepOptions">The unkeyed step options, which say whether plain text is allowed.</param>
/// <param name="processor">Turns a message into a start or an event.</param>
/// <param name="connections">Looks up the connection.</param>
/// <param name="redactor">Takes the secrets of the connection out of what the service says.</param>
/// <param name="connector">Opens the link, which is the consumer's own.</param>
/// <param name="time">Waits between two tries.</param>
/// <param name="logger">Receives the failures.</param>
/// <remarks>
/// <para>
/// A message is received under a lock. It is completed when the processor accepted it, found it a duplicate or filtered it out, and dead
/// lettered with the reason code when it was rejected. Until then the lock is renewed, for at most
/// <see cref="ServiceBusConsumerOptions.MaxLockRenewalDuration"/>, so a consumer that stops leaves the message to come again.
/// </para>
/// <para>
/// While the processor holds because the store is away, further messages wait unsettled, so the consumer holds at most
/// <c>MaxConcurrency</c> of them and nothing is fetched ahead. An outage longer than the lock renewal lets the locks expire: the service then
/// gives the messages out again and counts each delivery, up to the maximum delivery count of the queue or subscription.
/// </para>
/// <para>
/// A source that requires sessions is not read, and the start of the host fails.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class ServiceBusConsumer(
	string name,
	IOptionsMonitor<ServiceBusConsumerOptions> options,
	IOptionsMonitor<WorkflowTriggerOptions> triggers,
	IOptionsMonitor<ServiceBusStepOptions> stepOptions,
	IWorkflowTriggerProcessor processor,
	IConnectionSource connections,
	IConnectionRedactor redactor,
	ServiceBusConnector connector,
	TimeProvider time,
	ILogger<ServiceBusConsumer>? logger) : BackgroundService
{
	/// <summary>The step name the consumer asks its connection for.</summary>
	public const string STEP_NAME = ServiceBusRegistration.STEP_PREFIX + "Consume";

	private static readonly TimeSpan _startCheckTimeout = TimeSpan.FromSeconds(10);

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">Thrown when the source requires sessions.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A service that cannot be asked at start is tried again later.")]
	public override async Task StartAsync(CancellationToken cancellationToken)
	{
		ServiceBusConsumerOptions settings = options.Get(name);
		try
		{
			using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			limit.CancelAfter(_startCheckTimeout);
			ConnectionDefinition connection = await connections.GetForStepAsync(settings.Connection, STEP_NAME, limit.Token).ConfigureAwait(false);
			IServiceBusLink link = await OpenAsync(connection, [], limit.Token).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable linkScope = link.ConfigureAwait(false);
			await link.CheckSourceAsync(Source(settings), limit.Token).ConfigureAwait(false);
		}
		catch (ServiceBusSessionRequiredException)
		{
			throw new InvalidOperationException(
				$"ServiceBus consumer '{name}' cannot read '{Source(settings)}': it requires sessions, which the consumer does not support.");
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			// The receive loop meets the same failure, logs it and tries again
		}

		await base.StartAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A service that cannot be used is tried again and does not stop the host.")]
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		ServiceBusConsumerOptions settings = options.Get(name);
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

				// A receive that lasted starts over; one that fails or ends at once waits longer each time
				if (time.GetElapsedTime(started) > backoff.MaxDelay)
				{
					delay = backoff.InitialDelay;
				}

				await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);
				delay = delay < backoff.MaxDelay / 2 ? delay * 2 : backoff.MaxDelay;
			}
		}
	}

	private static ServiceBusSource Source(ServiceBusConsumerOptions settings)
		=> string.IsNullOrWhiteSpace(settings.Queue)
			? new ServiceBusSource("", settings.Topic, settings.Subscription)
			: new ServiceBusSource(settings.Queue, "", "");

	private Task<IServiceBusLink> OpenAsync(ConnectionDefinition connection, List<string> secretForms, CancellationToken cancellationToken)
		=> connector.OpenAsync(connection, stepOptions.Get(Options.DefaultName).AllowPlaintext, secretForms, cancellationToken);

	// Receives until the receive cannot go on or the host stops; the dispatches end first, then the receive, then the link
	private async Task ConsumeAsync(
		ConnectionDefinition connection, ServiceBusConsumerOptions settings, List<string> secretForms, CancellationToken stoppingToken)
	{
		IServiceBusLink link = await OpenAsync(connection, secretForms, stoppingToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable linkScope = link.ConfigureAwait(false);

		ServiceBusSource source = Source(settings);
		await link.CheckSourceAsync(source, stoppingToken).ConfigureAwait(false);

		using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
		IServiceBusSubscription subscription = await link.SubscribeAsync(
			source,
			triggers.Get(name).MaxConcurrency,
			settings.MaxLockRenewalDuration,
			delivery => HandleAsync(delivery, connection, secretForms, ended.Token),
			exception => LogAsync(exception, connection, secretForms),
			stoppingToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable subscriptionScope = subscription.ConfigureAwait(false);

		try
		{
			Exception reason = await subscription.Closed.WaitAsync(stoppingToken).ConfigureAwait(false);
			ExceptionDispatchInfo.Throw(reason);
		}
		finally
		{
			await ended.CancelAsync().ConfigureAwait(false);
		}
	}

	// Never throws: the client would abandon the message, and it would come again at once
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The client must not see a failure of the handler.")]
	private async Task HandleAsync(
		ServiceBusDelivery delivery, ConnectionDefinition connection, List<string> secretForms, CancellationToken stoppingToken)
	{
		try
		{
			await processor.WaitWhileHoldingAsync(name, stoppingToken).ConfigureAwait(false);
			WorkflowTriggerResult result = await processor.ProcessAsync(name, delivery.Message, stoppingToken).ConfigureAwait(false);
			switch (result.Outcome)
			{
				case WorkflowTriggerOutcome.Accepted or WorkflowTriggerOutcome.Duplicate or WorkflowTriggerOutcome.Filtered:
					await delivery.CompleteAsync(stoppingToken).ConfigureAwait(false);
					break;

				case WorkflowTriggerOutcome.Rejected:
					await delivery.DeadLetterAsync(result.Reason ?? "rejected", stoppingToken).ConfigureAwait(false);
					break;
			}
		}
		catch (Exception) when (stoppingToken.IsCancellationRequested)
		{
			// The host stops or the receive ended: the message stays unsettled
		}
		catch (Exception exception)
		{
			// A lost lock among them: the message comes again and is de-duplicated
			await LogAsync(exception, connection, secretForms).ConfigureAwait(false);
		}
	}

	// No cancellation token: a failure is logged also when the host stops.
	private async Task LogAsync(Exception exception, ConnectionDefinition? connection, List<string> secretForms)
	{
		StepFailureException failure = await ServiceBusFailure.CreateAsync(
			exception, redactor, connection, $"ServiceBus consumer '{name}' failed", secretForms).ConfigureAwait(false);
		logger?.LogException(failure.Message, failure);
	}
}
