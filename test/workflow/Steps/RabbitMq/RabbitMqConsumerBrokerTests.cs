// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

using RabbitMQ.Client;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>Where the messages of a queue end up, against a real broker.</summary>
/// <param name="server">The broker.</param>
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The disposal of a test object may resume anywhere.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Docker")]
public sealed class RabbitMqConsumerBrokerTests(RabbitMqBrokerFixture server) : IClassFixture<RabbitMqBrokerFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// The instance is found by the value of an allowed header, and the filter sees nothing of a header that is not allowed.
	[Fact]
	public async Task Consumer_AcceptedMessage_StartsTheWorkflowWithTheAllowedHeadersAndLeavesTheQueue()
	{
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(static options =>
		{
			options.Trigger.HeaderAllowList.Add("x-tenant");
			options.Trigger.MessageKeyExpression = "headers.\"x-tenant\"";
			options.Trigger.Filter = "headers.\"x-internal\" == `null`";
		}).ConfigureAwait(true);

		await broker.SendAsync("{\"order\":1}", "id-1", new() { ["x-tenant"] = "north", ["x-internal"] = "hidden" }).ConfigureAwait(true);
		await broker.SendAsync("{}", "id-last", new() { ["x-tenant"] = "last" }).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(async () => await host.InstanceAsync("last").ConfigureAwait(true) is not null).ConfigureAwait(true);
		await host.StopAsync().ConfigureAwait(true);

		Assert.NotNull(await host.InstanceAsync("north").ConfigureAwait(true));
		await broker.AssertOnlyTheLastIsLeftAsync().ConfigureAwait(true);
	}

	[Fact]
	public async Task Consumer_DuplicateAndFilteredMessages_LeaveTheQueueAndAreNotDeadLettered()
	{
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(static options =>
		{
			options.Trigger.Filter = "body.order != `0`";
		}).ConfigureAwait(true);

		await broker.SendAsync("{\"order\":1}", "id-1").ConfigureAwait(true);
		await broker.SendAsync("{\"order\":1}", "id-1").ConfigureAwait(true);
		await broker.SendAsync("{\"order\":0}", "id-filtered").ConfigureAwait(true);
		await broker.SendAsync("{\"order\":2}", "id-last").ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(async () => await host.InstanceAsync("id-last").ConfigureAwait(true) is not null).ConfigureAwait(true);
		await host.StopAsync().ConfigureAwait(true);

		Assert.NotNull(await host.InstanceAsync("id-1").ConfigureAwait(true));
		Assert.Null(await host.InstanceAsync("id-filtered").ConfigureAwait(true));
		await broker.AssertOnlyTheLastIsLeftAsync().ConfigureAwait(true);
		Assert.Equal(0u, await broker.CountAsync(broker.DeadQueue).ConfigureAwait(true));
	}

	[Fact]
	public async Task Consumer_RejectedMessage_GoesToTheDeadLetterQueueWithItsReason()
	{
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync().ConfigureAwait(true);

		await broker.SendAsync("not json", "id-bad").ConfigureAwait(true);
		await broker.SendAsync("{}", "id-last").ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(async () => await host.InstanceAsync("id-last").ConfigureAwait(true) is not null).ConfigureAwait(true);
		await host.StopAsync().ConfigureAwait(true);

		BasicGetResult dead = (await broker.Channel.BasicGetAsync(broker.DeadQueue, autoAck: true, Token).ConfigureAwait(true))!;
		Assert.Equal("not json", Encoding.UTF8.GetString(dead.Body.Span));
		Assert.Equal("id-bad", dead.BasicProperties.MessageId);
		Assert.Equal("invalid-body", Encoding.UTF8.GetString((byte[])dead.BasicProperties.Headers!["goldbull-dead-letter-reason"]!));
		await broker.AssertOnlyTheLastIsLeftAsync().ConfigureAwait(true);
	}

	[Fact]
	public async Task Consumer_BrokerDeadLettering_LeavesTheRejectedMessageToThePolicyOfTheQueue()
	{
		await using Broker broker = await Broker.OpenAsync(server, brokerDeadLettering: true).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(static options =>
		{
			options.DeadLetterQueue = null;
			options.UseBrokerDeadLettering = true;
		}).ConfigureAwait(true);

		await broker.SendAsync("not json", "id-bad").ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(async () => await broker.CountAsync(broker.DeadQueue).ConfigureAwait(true) == 1).ConfigureAwait(true);
		await host.StopAsync().ConfigureAwait(true);

		Assert.Equal(0u, await broker.CountAsync(broker.Queue).ConfigureAwait(true));
	}

	[Fact]
	public async Task Consumer_MissingDeadLetterQueue_KeepsTheRejectedMessage()
	{
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		string missing = broker.DeadQueue + ".missing";
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(options => options.DeadLetterQueue = missing).ConfigureAwait(true);

		await broker.SendAsync("zq9-body", "id-bad").ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => host.Log.Text.Contains("could not route", StringComparison.Ordinal)).ConfigureAwait(true);
		await host.StopAsync().ConfigureAwait(true);

		await RabbitMqConsumerHost.UntilAsync(async () => await broker.CountAsync(broker.Queue).ConfigureAwait(true) == 1).ConfigureAwait(true);
		Assert.DoesNotContain("zq9-body", host.Log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Consumer_DeadLetterQueueDeclaredLater_ReceivesTheWaitingMessage()
	{
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		string late = broker.DeadQueue + ".late";
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(options => options.DeadLetterQueue = late).ConfigureAwait(true);
		await broker.SendAsync("not json", "id-bad").ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => host.Log.Text.Contains("could not route", StringComparison.Ordinal)).ConfigureAwait(true);

		await broker.DeclareAsync(late).ConfigureAwait(true);

		await broker.SendAsync("{}", "id-last").ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(async () => await host.InstanceAsync("id-last").ConfigureAwait(true) is not null).ConfigureAwait(true);
		await host.StopAsync().ConfigureAwait(true);
		Assert.Equal(1u, await broker.CountAsync(late).ConfigureAwait(true));
		await broker.AssertOnlyTheLastIsLeftAsync().ConfigureAwait(true);
	}

	// The acceptance of back-pressure: two unsettled messages, the third stays in the queue, and nothing is dead lettered.
	[Fact]
	public async Task Consumer_StoreOutage_HoldsAtMostMaxConcurrencyAndLosesNothing()
	{
		StoreOutage outage = new() { Active = true };
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		await SendThreeAsync(broker).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(Two, outage: outage).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => outage.Calls > 20).ConfigureAwait(true);

		Assert.Equal(1u, await broker.CountAsync(broker.Queue).ConfigureAwait(true));
		Assert.Equal(0u, await broker.CountAsync(broker.DeadQueue).ConfigureAwait(true));
		outage.Active = false;

		await AllStartedAsync(host).ConfigureAwait(true);
		Assert.Equal(0u, await broker.CountAsync(broker.DeadQueue).ConfigureAwait(true));
	}

	[Fact]
	public async Task Consumer_StoppedWhileHolding_LeavesEveryMessageInTheQueue()
	{
		StoreOutage outage = new() { Active = true };
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		await SendThreeAsync(broker).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(Two, outage: outage).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => outage.Calls > 5).ConfigureAwait(true);

		await host.StopAsync().ConfigureAwait(true);

		await RabbitMqConsumerHost.UntilAsync(async () => await broker.CountAsync(broker.Queue).ConfigureAwait(true) == 3).ConfigureAwait(true);
		Assert.Equal(0u, await broker.CountAsync(broker.DeadQueue).ConfigureAwait(true));
	}

	[Fact]
	public async Task Consumer_BrokerRestartDuringAnOutage_LosesNothing()
	{
		StoreOutage outage = new() { Active = true };
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		await SendThreeAsync(broker).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(Two, outage: outage).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => outage.Calls > 5).ConfigureAwait(true);

		await server.ControlAsync("stop_app").ConfigureAwait(true);
		await server.ControlAsync("start_app").ConfigureAwait(true);
		await broker.ReopenAsync().ConfigureAwait(true);
		outage.Active = false;

		await AllStartedAsync(host).ConfigureAwait(true);
		Assert.Equal(0u, await broker.CountAsync(broker.DeadQueue).ConfigureAwait(true));
	}

	[Fact]
	public async Task Consumer_ConnectionClosedByTheBroker_ConsumesAgain()
	{
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync().ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(async () => await broker.ConsumersAsync().ConfigureAwait(true) == 1).ConfigureAwait(true);

		await server.ControlAsync("close_all_connections", "closed by the test").ConfigureAwait(true);
		await broker.ReopenAsync().ConfigureAwait(true);
		await broker.SendAsync("{}", "id-after").ConfigureAwait(true);

		await RabbitMqConsumerHost.UntilAsync(async () => await host.InstanceAsync("id-after").ConfigureAwait(true) is not null).ConfigureAwait(true);
	}

	// Deleting the queue makes the broker send basic.cancel while the channel stays open. The only slot is busy meanwhile.
	[Fact]
	public async Task Consumer_CancelledByTheBrokerWhileBusy_SubscribesAgain()
	{
		GatedProcessor processor = new();
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(processor: processor).ConfigureAwait(true);
		await broker.SendAsync("{}", "id-1").ConfigureAwait(true);
		await processor.Entered.Task.WaitAsync(Token).ConfigureAwait(true);

		_ = await broker.Channel.QueueDeleteAsync(broker.Queue, cancellationToken: Token).ConfigureAwait(true);
		await RabbitMqConsumerHost.UntilAsync(() => host.Log.Text.Contains("ended the subscription", StringComparison.Ordinal)).ConfigureAwait(true);
		await broker.DeclareAsync(broker.Queue).ConfigureAwait(true);

		await RabbitMqConsumerHost.UntilAsync(async () => await broker.ConsumersAsync().ConfigureAwait(true) == 1).ConfigureAwait(true);
	}

	// The acknowledgement timeout of a quorum queue, one second here. The broker checks it about once a minute, so this is slow.
	[Fact]
	public async Task Consumer_AcknowledgementTimeout_ReceivesTheMessageAgain()
	{
		SlowFirstProcessor processor = new();
		await using Broker broker = await Broker.OpenAsync(server).ConfigureAwait(true);
		_ = await broker.Channel.QueueDeleteAsync(broker.Queue, cancellationToken: Token).ConfigureAwait(true);
		await broker.DeclareAsync(broker.Queue, new() { ["x-queue-type"] = "quorum", ["x-consumer-timeout"] = 1000 }).ConfigureAwait(true);
		await using RabbitMqConsumerHost host = await broker.ConsumeAsync(processor: processor).ConfigureAwait(true);
		await broker.SendAsync("{}", "id-slow").ConfigureAwait(true);

		await processor.Redelivered.Task.WaitAsync(TimeSpan.FromMinutes(3), Token).ConfigureAwait(true);

		Assert.Contains("ended the subscription", host.Log.Text, StringComparison.Ordinal);
		Assert.True(processor.FirstGivenUp);
	}

	private static void Two(RabbitMqConsumerOptions options) => options.Trigger.MaxConcurrency = 2;

	private static async Task SendThreeAsync(Broker broker)
	{
		foreach (string id in (string[])["id-1", "id-2", "id-3"])
		{
			await broker.SendAsync("{}", id).ConfigureAwait(true);
		}
	}

	private static Task AllStartedAsync(RabbitMqConsumerHost host) => RabbitMqConsumerHost.UntilAsync(async () =>
		await host.InstanceAsync("id-1").ConfigureAwait(true) is not null
		&& await host.InstanceAsync("id-2").ConfigureAwait(true) is not null
		&& await host.InstanceAsync("id-3").ConfigureAwait(true) is not null);

	// Never settles the first delivery and accepts what comes after it.
	private sealed class SlowFirstProcessor : IWorkflowTriggerProcessor
	{
		private int _calls;

		public TaskCompletionSource Redelivered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public bool FirstGivenUp { get; private set; }

		public async Task<WorkflowTriggerResult> ProcessAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default)
		{
			if (Interlocked.Increment(ref _calls) == 1)
			{
				try
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					FirstGivenUp = true;
					throw;
				}
			}

			_ = Redelivered.TrySetResult();
			return new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted);
		}

		public Task WaitWhileHoldingAsync(string subscription, CancellationToken cancellationToken = default) => Task.CompletedTask;
	}

	// Two fresh queues and a channel of the test's own; the consumer under test declares nothing. It takes one delivery at a time, so the
	// message sent last is started only after the ones before it are settled.
	private sealed class Broker : IAsyncDisposable
	{
		private readonly RabbitMqBrokerFixture _server;
		private IConnection _connection;

		private Broker(RabbitMqBrokerFixture server, IConnection connection, IChannel channel)
		{
			_server = server;
			_connection = connection;
			Channel = channel;
		}

		public IChannel Channel { get; private set; }

		public string Queue { get; } = Guid.NewGuid().ToString("N");

		public string DeadQueue => Queue + ".dead";

		public static async Task<Broker> OpenAsync(RabbitMqBrokerFixture server, bool brokerDeadLettering = false)
		{
			ConnectionFactory factory = new() { Uri = server.RequireAddress() };
			IConnection connection = await factory.CreateConnectionAsync(Token).ConfigureAwait(true);
			Broker broker = new(server, connection, await connection.CreateChannelAsync(cancellationToken: Token).ConfigureAwait(true));
			await broker.DeclareAsync(broker.DeadQueue).ConfigureAwait(true);
			await broker.DeclareAsync(broker.Queue, brokerDeadLettering
				? new() { ["x-dead-letter-exchange"] = "", ["x-dead-letter-routing-key"] = broker.DeadQueue }
				: null).ConfigureAwait(true);
			return broker;
		}

		// A broker that restarted or closed every connection took the one of the test along.
		public async Task ReopenAsync()
		{
			await Channel.DisposeAsync().ConfigureAwait(true);
			await _connection.DisposeAsync().ConfigureAwait(true);
			ConnectionFactory factory = new() { Uri = _server.RequireAddress() };
			_connection = await factory.CreateConnectionAsync(Token).ConfigureAwait(true);
			Channel = await _connection.CreateChannelAsync(cancellationToken: Token).ConfigureAwait(true);
		}

		public async Task<uint> ConsumersAsync()
			=> (await Channel.QueueDeclarePassiveAsync(Queue, Token).ConfigureAwait(true)).ConsumerCount;

		public async Task DeclareAsync(string queue, Dictionary<string, object?>? arguments = null)
			=> _ = await Channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, arguments, cancellationToken: Token)
				.ConfigureAwait(true);

		public Task<uint> CountAsync(string queue) => Channel.MessageCountAsync(queue, Token);

		// The acknowledgement of the last message may still be on its way when the consumer stops, so that one may come back.
		public async Task AssertOnlyTheLastIsLeftAsync()
		{
			while (await Channel.BasicGetAsync(Queue, autoAck: true, Token).ConfigureAwait(true) is { } left)
			{
				Assert.Equal("id-last", left.BasicProperties.MessageId);
			}
		}

		public async Task SendAsync(string body, string messageId, Dictionary<string, object?>? headers = null)
			=> await Channel.BasicPublishAsync(
				"", Queue, mandatory: true, new BasicProperties { MessageId = messageId, Headers = headers, Persistent = true }, Encoding.UTF8.GetBytes(body), Token)
				.ConfigureAwait(true);

		public Task<RabbitMqConsumerHost> ConsumeAsync(
			Action<RabbitMqConsumerOptions>? configure = null, IWorkflowTriggerProcessor? processor = null, StoreOutage? outage = null)
		{
			Uri address = _server.RequireAddress();
			return RabbitMqConsumerHost.StartAsync(
				options =>
				{
					options.Queue = Queue;
					options.DeadLetterQueue = DeadQueue;
					options.Trigger.MaxConcurrency = 1;
					configure?.Invoke(options);
				},
				RabbitMqStepsHost.Connection(
					("Host", address.Host),
					("Port", address.Port.ToString(CultureInfo.InvariantCulture)),
					("Tls", "false"),
					("Auth:UserName", RabbitMqBrokerFixture.USER),
					("Auth:Password", _server.Password)),
				allowPlaintext: true,
				processor: processor,
				outage: outage);
		}

		public async ValueTask DisposeAsync()
		{
			await Channel.DisposeAsync().ConfigureAwait(true);
			await _connection.DisposeAsync().ConfigureAwait(true);
		}
	}
}
