// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Messaging.ServiceBus;

using GoldBull.Workflow.Steps.ServiceBus.Internal;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>How the consumer receives and settles, with the client library and the processor stood in for.</summary>
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The disposal of a test object may resume anywhere.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceBusConsumerTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("orders.in", "", "", 1, "orders.in")]
	[InlineData("", "events", "orders", 5, "events/orders")]
	public async Task Consumer_ReceivesItsSourceWithItsLimits(string queue, string topic, string subscription, int maxConcurrency, string source)
	{
		FakeServiceBus bus = new();

		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(
			options =>
			{
				options.Queue = queue;
				options.Topic = topic;
				options.Subscription = subscription;
				options.MaxLockRenewalDuration = TimeSpan.FromMinutes(20);
				options.Trigger.MaxConcurrency = maxConcurrency;
			},
			bus: bus).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed).ConfigureAwait(true);

		(ServiceBusSource read, int calls, TimeSpan renewal) = Assert.Single(bus.Subscriptions);
		Assert.Equal((source, maxConcurrency, TimeSpan.FromMinutes(20)), (read.ToString(), calls, renewal));
	}

	[Fact]
	public async Task Consumer_ServiceDownAtStart_IsTriedAgainUntilItReceives()
	{
		FakeServiceBus bus = new() { ConnectFailures = 3 };

		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(bus: bus).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed).ConfigureAwait(true);

		_ = Assert.Single(bus.Subscriptions);
	}

	// The consumer asks for the connection as the step ServiceBus/Consume.
	[Theory]
	[InlineData("Other/*", false)]
	[InlineData("ServiceBus/Send", false)]
	[InlineData("ServiceBus/Consume", true)]
	public async Task Consumer_ConnectionRestrictedToSteps_ConnectsOnlyWhenItsNameIsListed(string allowed, bool admitted)
	{
		FakeServiceBus bus = new();
		Dictionary<string, string?> settings = ServiceBusStepsHost.Connection();
		settings[$"Connections:{ServiceBusStepsHost.NAME}:AllowedSteps:0"] = allowed;

		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(settings: settings, bus: bus).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed || host.Log.Text.Contains("StepNotAllowed", StringComparison.Ordinal))
			.ConfigureAwait(true);

		Assert.Equal(admitted, bus.IsSubscribed);
		Assert.Equal(admitted, bus.Connections.Count > 0);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Consumer_PlaintextConnection_NeedsTheConsentOfTheHost(bool allowed)
	{
		FakeServiceBus bus = new();

		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(
			settings: ServiceBusStepsHost.Connection(ServiceBusStepsHost.CONNECTION_STRING + ";UseDevelopmentEmulator=true"),
			bus: bus, allowPlaintext: allowed).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed || host.Log.Text.Contains("AllowPlaintext", StringComparison.Ordinal))
			.ConfigureAwait(true);

		Assert.Equal(allowed, bus.IsSubscribed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Consumer_SecretRepeatedByTheClient_IsNotInTheLog(bool whileReceiving)
	{
		InvalidOperationException failure = new($"refused '{ServiceBusStepsHost.KEY}'");
		FakeServiceBus bus = whileReceiving ? new() : new() { ConnectFailure = failure };

		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(bus: bus).ConfigureAwait(true);
		if (whileReceiving)
		{
			await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed).ConfigureAwait(true);
			await bus.ReportAsync(failure).ConfigureAwait(true);
		}

		await ServiceBusConsumerHost.UntilAsync(() => host.Log.Text.Contains("refused", StringComparison.Ordinal)).ConfigureAwait(true);

		Assert.DoesNotContain(ServiceBusStepsHost.KEY, host.Log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Consumer_DispatchStillRunning_LeavesTheMessageUnsettled()
	{
		FakeServiceBus bus = new();
		GatedProcessor processor = new();
		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(bus: bus, processor: processor).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed).ConfigureAwait(true);

		Task handled = bus.DeliverAsync("id-7");
		await processor.Entered.Task.WaitAsync(Token).ConfigureAwait(true);

		Assert.False(handled.IsCompleted);
		Assert.Empty(bus.Completed);
		processor.Settle.SetResult(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted));
		await handled.ConfigureAwait(true);
		Assert.Equal(["id-7"], bus.Completed);
	}

	[Theory]
	[InlineData(WorkflowTriggerOutcome.Accepted, null, null)]
	[InlineData(WorkflowTriggerOutcome.Duplicate, null, null)]
	[InlineData(WorkflowTriggerOutcome.Filtered, null, null)]
	[InlineData(WorkflowTriggerOutcome.Rejected, "no-key", "no-key")]
	[InlineData(WorkflowTriggerOutcome.Rejected, null, "rejected")]
	public async Task Consumer_SettledResult_CompletesOrDeadLettersTheMessage(WorkflowTriggerOutcome outcome, string? reason, string? deadLetter)
	{
		FakeServiceBus bus = new();
		GatedProcessor processor = new();
		processor.Settle.SetResult(new WorkflowTriggerResult(outcome, reason));
		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(bus: bus, processor: processor).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed).ConfigureAwait(true);

		await bus.DeliverAsync("id-1").ConfigureAwait(true);

		if (deadLetter is null)
		{
			Assert.Equal(["id-1"], bus.Completed);
			Assert.Empty(bus.DeadLetters);
		}
		else
		{
			Assert.Equal([("id-1", deadLetter)], bus.DeadLetters);
			Assert.Empty(bus.Completed);
		}
	}

	[Fact]
	public async Task Consumer_StoppedWhileDispatching_SettlesNothing()
	{
		FakeServiceBus bus = new();
		GatedProcessor processor = new();
		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(bus: bus, processor: processor).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed).ConfigureAwait(true);
		Task handled = bus.DeliverAsync();
		await processor.Entered.Task.WaitAsync(Token).ConfigureAwait(true);

		await host.StopAsync().ConfigureAwait(true);
		await handled.ConfigureAwait(true);

		Assert.Empty(bus.Completed);
		Assert.Empty(bus.DeadLetters);
		// The link that checked the source at start, and the one that received
		Assert.Equal(2, bus.DisposedLinks);
	}

	// While one dispatch is being repeated the store is away: what else arrives waits and takes no part.
	[Fact]
	public async Task Consumer_WhileTheProcessorHolds_DoesNotDispatchFurtherMessages()
	{
		FakeServiceBus bus = new();
		GatedProcessor processor = new() { Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
		processor.Settle.SetResult(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted));
		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(bus: bus, processor: processor).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed).ConfigureAwait(true);

		Task handled = bus.DeliverAsync("id-4");

		Assert.False(handled.IsCompleted);
		Assert.False(processor.Entered.Task.IsCompleted);
		Assert.Empty(bus.Completed);
		processor.Release.SetResult();
		await handled.ConfigureAwait(true);
		Assert.Equal(["id-4"], bus.Completed);
	}

	// A lost lock means the service gives the message out again; the handler must not throw, or the client would abandon it.
	[Fact]
	public async Task Consumer_LockLostWhenSettling_IsLoggedAndLeftToRedelivery()
	{
		FakeServiceBus bus = new() { SettleFailure = new ServiceBusException("gone", ServiceBusFailureReason.MessageLockLost) };
		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(bus: bus).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed).ConfigureAwait(true);

		await bus.DeliverAsync(body: "not json zq9-body").ConfigureAwait(true);

		Assert.Contains("MessageLockLost", host.Log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("zq9-body", host.Log.Text, StringComparison.Ordinal);
		Assert.Empty(bus.DeadLetters);
	}

	[Fact]
	public async Task Consumer_ReceiveThatCannotGoOn_IsOpenedAgain()
	{
		FakeServiceBus bus = new();
		await using ServiceBusConsumerHost host = await ServiceBusConsumerHost.StartAsync(bus: bus).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(() => bus.IsSubscribed).ConfigureAwait(true);

		bus.CloseSubscription(new UnauthorizedAccessException("the key was rotated"));
		await ServiceBusConsumerHost.UntilAsync(() => bus.Subscriptions.Count == 2).ConfigureAwait(true);

		Assert.Contains("the key was rotated", host.Log.Text, StringComparison.Ordinal);
		// The link that checked the source at start, and the one whose receive ended
		Assert.Equal(2, bus.DisposedLinks);
	}

	[Fact]
	public async Task Consumer_SourceThatRequiresSessions_FailsToStartSayingSo()
	{
		FakeServiceBus bus = new() { CheckFailure = new ServiceBusSessionRequiredException("sessions") };

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() => ServiceBusConsumerHost.StartAsync(bus: bus)).ConfigureAwait(true);

		Assert.Contains("orders.in", failure.Message, StringComparison.Ordinal);
		Assert.Contains("sessions", failure.Message, StringComparison.Ordinal);
		Assert.Empty(bus.Subscriptions);
	}

	[Fact]
	public void Consumer_Message_IsReadWithItsPropertiesAsHeaderText()
	{
		ServiceBusReceivedMessage received = ServiceBusModelFactory.ServiceBusReceivedMessage(
			body: new BinaryData("{}"), messageId: "id-1", subject: "created", contentType: "application/json",
			properties: new Dictionary<string, object> { ["x-tenant"] = "a", ["x-attempt"] = 2, ["x-express"] = true },
			enqueuedTime: DateTimeOffset.FromUnixTimeSeconds(1_700_000_000));

		WorkflowTriggerMessage message = ServiceBusDelivery.Read(received);

		Assert.Equal(("id-1", "created", "application/json", "{}"), (message.MessageId, message.Subject, message.ContentType, Encoding(message)));
		Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), message.SentAt);
		Assert.Equal(
			[("x-attempt", "2"), ("x-express", "True"), ("x-tenant", "a")],
			message.Headers.OrderBy(static header => header.Key, StringComparer.Ordinal).Select(static header => (header.Key, header.Value)));
	}

	// A sender that sets no id must not give every such message the same empty key.
	[Fact]
	public void Consumer_Message_WithoutAnId_HasNone()
		=> Assert.Null(ServiceBusDelivery.Read(ServiceBusModelFactory.ServiceBusReceivedMessage(body: new BinaryData("{}"))).MessageId);

	private static string Encoding(WorkflowTriggerMessage message) => System.Text.Encoding.UTF8.GetString(message.Body.Span);
}
