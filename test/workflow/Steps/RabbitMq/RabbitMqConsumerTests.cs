// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Workflow.Steps.RabbitMq.Internal;

using RabbitMQ.Client;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>How the consumer connects and settles, with the client library and the processor stood in for.</summary>
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The disposal of a test object may resume anywhere.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RabbitMqConsumerTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Consumer_BrokerDownAtStart_IsTriedAgainUntilItSubscribes()
	{
		FakeRabbitMqBroker broker = new() { ConnectFailures = 3 };

		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);

		Assert.Equal(4, broker.Connections.Count);
		Assert.Equal("orders.in", Assert.Single(broker.Subscriptions).Queue);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(5)]
	public async Task Consumer_PrefetchIsMaxConcurrency(int maxConcurrency)
	{
		FakeRabbitMqBroker broker = new();

		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(
			options =>
			{
				Dead(options);
				options.Trigger.MaxConcurrency = maxConcurrency;
			},
			broker: broker).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);

		Assert.Equal(maxConcurrency, Assert.Single(broker.Subscriptions).Prefetch);
	}

	// The consumer asks for the connection as the step RabbitMq/Consume.
	[Theory]
	[InlineData("Other/*", false)]
	[InlineData("RabbitMq/Publish", false)]
	[InlineData("RabbitMq/Consume", true)]
	public async Task Consumer_ConnectionRestrictedToSteps_ConnectsOnlyWhenItsNameIsListed(string allowed, bool admitted)
	{
		FakeRabbitMqBroker broker = new();

		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(
			Dead, RabbitMqStepsHost.Connection(("AllowedSteps:0", allowed)), broker).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed || host.Log.Text.Contains("StepNotAllowed", StringComparison.Ordinal))
			.ConfigureAwait(true);

		Assert.Equal(admitted, broker.IsSubscribed);
		Assert.Equal(admitted, broker.Connections.Count > 0);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Consumer_PlaintextConnection_NeedsTheConsentOfTheHost(bool allowed)
	{
		FakeRabbitMqBroker broker = new();

		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(
			Dead, RabbitMqStepsHost.Connection(("Tls", "false")), broker, allowed).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed || host.Log.Text.Contains("AllowPlaintext", StringComparison.Ordinal))
			.ConfigureAwait(true);

		Assert.Equal(allowed, broker.IsSubscribed);
	}

	[Fact]
	public async Task Consumer_SecretRepeatedByTheClient_IsNotInTheLog()
	{
		FakeRabbitMqBroker broker = new() { ConnectFailure = new InvalidOperationException($"refused '{RabbitMqStepsHost.PASSWORD}'") };

		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => host.Log.Text.Contains("refused", StringComparison.Ordinal)).ConfigureAwait(true);

		Assert.DoesNotContain(RabbitMqStepsHost.PASSWORD, host.Log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Consumer_DispatchStillRunning_LeavesTheDeliveryUnsettled()
	{
		FakeRabbitMqBroker broker = new();
		GatedProcessor processor = new();
		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker, processor: processor).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);

		Task handled = broker.DeliverAsync(tag: 7);
		await processor.Entered.Task.WaitAsync(Token).ConfigureAwait(true);

		Assert.False(handled.IsCompleted);
		Assert.Empty(broker.Acknowledged);
		processor.Settle.SetResult(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted));
		await handled.ConfigureAwait(true);
		Assert.Equal([7UL], broker.Acknowledged);
	}

	[Fact]
	public async Task Consumer_StoppedWhileDispatching_SettlesNothing()
	{
		FakeRabbitMqBroker broker = new();
		GatedProcessor processor = new();
		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker, processor: processor).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);
		Task handled = broker.DeliverAsync(tag: 7);
		await processor.Entered.Task.WaitAsync(Token).ConfigureAwait(true);

		await host.StopAsync().ConfigureAwait(true);
		await handled.ConfigureAwait(true);

		Assert.Empty(broker.Acknowledged);
		Assert.Empty(broker.Rejected);
		Assert.Empty(broker.DeadLetters);
	}

	[Fact]
	public async Task Consumer_DeadLetterNotConfirmed_IsTriedAgainAndOnlyThenAcknowledged()
	{
		FakeRabbitMqBroker broker = new() { DeadLetterFailures = 3 };
		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);

		await broker.DeliverAsync(tag: 9, body: "not json zq9-body").ConfigureAwait(true);

		Assert.Equal(4, broker.DeadLetterTries);
		Assert.Equal([("orders.dead", WorkflowTriggerReasons.INVALID_BODY)], broker.DeadLetters);
		Assert.Equal([9UL], broker.Acknowledged);
		Assert.DoesNotContain("zq9-body", host.Log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Consumer_BrokerDeadLettering_RejectsWithoutAcknowledging()
	{
		FakeRabbitMqBroker broker = new();
		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(
			static options => options.UseBrokerDeadLettering = true, broker: broker).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);

		await broker.DeliverAsync(tag: 3, body: "not json").ConfigureAwait(true);

		Assert.Equal([3UL], broker.Rejected);
		Assert.Empty(broker.Acknowledged);
		Assert.Empty(broker.DeadLetters);
	}

	[Theory]
	[InlineData("CONNECTION_FORCED")]
	[InlineData("the consumer was cancelled")]
	public async Task Consumer_SubscriptionEndedByTheBroker_SubscribesAgain(string reason)
	{
		FakeRabbitMqBroker broker = new();
		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);

		broker.CloseSubscription(reason);
		await RabbitMqConsumerHost.UntilAsync(() => broker.Subscriptions.Count == 2).ConfigureAwait(true);

		Assert.Contains(reason, host.Log.Text, StringComparison.Ordinal);
		Assert.Equal(2, broker.Connections.Count);
		Assert.Equal(1, broker.DisposedLinks);
	}

	// The broker takes an unsettled message back, so the dispatch of the old subscription has nothing left to settle.
	[Fact]
	public async Task Consumer_SubscriptionEndedWhileDispatching_GivesUpTheDeliveryAndSubscribesAgain()
	{
		FakeRabbitMqBroker broker = new();
		GatedProcessor processor = new();
		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker, processor: processor).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);
		Task handled = broker.DeliverAsync(tag: 7);
		await processor.Entered.Task.WaitAsync(Token).ConfigureAwait(true);

		broker.CloseSubscription("PRECONDITION_FAILED");
		await handled.WaitAsync(TimeSpan.FromSeconds(30), Token).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.Subscriptions.Count == 2).ConfigureAwait(true);

		Assert.Empty(broker.Acknowledged);
		Assert.Empty(broker.Rejected);
		Assert.Empty(broker.DeadLetters);
	}

	// A delivery that nothing settles keeps its prefetch slot, and as many of them as MaxConcurrency stop the queue. Giving up the subscription
	// makes the broker take them back.
	[Fact]
	public async Task Consumer_DispatchThrows_GivesUpTheSubscriptionSoThatTheDeliveryComesAgain()
	{
		FakeRabbitMqBroker broker = new();
		GatedProcessor processor = new();
		processor.Settle.SetException(new InvalidOperationException("no client of that key"));
		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker, processor: processor).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);

		await broker.DeliverAsync(tag: 7).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.Subscriptions.Count == 2).ConfigureAwait(true);

		Assert.Contains("no client of that key", host.Log.Text, StringComparison.Ordinal);
		Assert.Empty(broker.Acknowledged);
		Assert.Empty(broker.Rejected);
		Assert.Equal(1, broker.DisposedLinks);
	}

	[Fact]
	public async Task Consumer_AcknowledgementFailsOnAnOpenChannel_GivesUpTheSubscription()
	{
		FakeRabbitMqBroker broker = new() { AcknowledgeFailure = new IOException("not written") };
		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);

		await broker.DeliverAsync(tag: 7).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.Subscriptions.Count == 2).ConfigureAwait(true);

		Assert.Contains("not written", host.Log.Text, StringComparison.Ordinal);
		Assert.Empty(broker.Acknowledged);
	}

	// While one dispatch is being repeated the store is away: what else arrives waits and takes no part.
	[Fact]
	public async Task Consumer_WhileTheProcessorHolds_DoesNotDispatchFurtherDeliveries()
	{
		FakeRabbitMqBroker broker = new();
		GatedProcessor processor = new();
		processor.Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		processor.Settle.SetResult(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted));
		await using RabbitMqConsumerHost host = await RabbitMqConsumerHost.StartAsync(Dead, broker: broker, processor: processor).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => broker.IsSubscribed).ConfigureAwait(true);

		Task handled = broker.DeliverAsync(tag: 4);

		Assert.False(handled.IsCompleted);
		Assert.False(processor.Entered.Task.IsCompleted);
		Assert.Empty(broker.Acknowledged);
		processor.Release.SetResult();
		await handled.ConfigureAwait(true);
		Assert.Equal([4UL], broker.Acknowledged);
	}

	// AMQP header strings arrive as bytes.
	[Fact]
	public void Consumer_Delivery_DecodesHeadersAsUtf8AndCopiesTheBody()
	{
		byte[] body = Encoding.UTF8.GetBytes("{}");
		BasicProperties properties = new()
		{
			MessageId = "id-1",
			ContentType = "application/json",
			Timestamp = new AmqpTimestamp(1_700_000_000),
			Headers = new Dictionary<string, object?>
			{
				["x-tenant"] = Encoding.UTF8.GetBytes("caf\u00e9"),
				["x-attempt"] = 2,
				["x-table"] = new Dictionary<string, object?>(),
				["x-nothing"] = null,
			},
		};

		RabbitMqDelivery delivery = RabbitMqDelivery.From(5, "orders.created", properties, body);
		body[0] = 0;

		WorkflowTriggerMessage message = delivery.Message;
		Assert.Equal(("id-1", "orders.created", "application/json"), (message.MessageId, message.Subject, message.ContentType));
		Assert.Equal((byte)'{', message.Body.Span[0]);
		Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), message.SentAt);
		Assert.Equal(
			[("x-attempt", "2"), ("x-tenant", "caf\u00e9")],
			message.Headers.OrderBy(static header => header.Key, StringComparer.Ordinal).Select(static header => (header.Key, header.Value)));
	}

	// A timestamp that no date can hold must not make the message impossible to handle.
	[Fact]
	public void Consumer_Delivery_WithATimestampOutOfRange_HasNoSentTime()
		=> Assert.Null(RabbitMqDelivery.From(1, "", new BasicProperties { Timestamp = new AmqpTimestamp(long.MaxValue) }, default).Message.SentAt);

	// The broker refuses a publish whose user_id is not the signed-in user, routes CC and BCC again and expires by expiration.
	[Fact]
	public void Consumer_DeadLetter_KeepsTheMessageButNotWhatWouldRouteExpireOrRefuseIt()
	{
		BasicProperties properties = new()
		{
			MessageId = "id-1",
			UserId = "someone",
			Expiration = "1000",
			Headers = new Dictionary<string, object?> { ["x-tenant"] = "a", ["CC"] = new List<object?> { "other" }, ["BCC"] = "other" },
		};

		BasicProperties copy = RabbitMqDelivery.From(1, "orders", properties, default).DeadLetterProperties("no-key");

		Assert.Equal("id-1", copy.MessageId);
		Assert.False(copy.IsUserIdPresent());
		Assert.False(copy.IsExpirationPresent());
		Assert.True(copy.Persistent);
		Assert.Equal(["goldbull-dead-letter-reason", "x-tenant"], copy.Headers!.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("no-key", copy.Headers["goldbull-dead-letter-reason"]);
	}

	private static void Dead(RabbitMqConsumerOptions options) => options.DeadLetterQueue = "orders.dead";
}
