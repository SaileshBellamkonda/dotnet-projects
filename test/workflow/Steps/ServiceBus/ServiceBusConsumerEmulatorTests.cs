// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Messaging.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>Where the messages of a queue or subscription end up, against the Service Bus emulator.</summary>
/// <param name="emulator">The emulator.</param>
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The disposal of a test object may resume anywhere.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Docker")]
public sealed class ServiceBusConsumerEmulatorTests(ServiceBusEmulatorFixture emulator) : IClassFixture<ServiceBusEmulatorFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Consumer_AcceptedMessage_StartsTheWorkflowAndLeavesTheQueue()
	{
		await using ServiceBusClient client = new(emulator.RequireConnectionString());
		await SendAsync(client, "accepted", "{\"order\":1}", "id-1").ConfigureAwait(true);

		await using ServiceBusConsumerHost host = await ConsumeAsync(static options =>
		{
			options.Queue = "accepted";
			options.Trigger.HeaderAllowList.Add("x-tenant");
			options.Trigger.MessageKeyExpression = "headers.\"x-tenant\"";
		}).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(async () => await host.InstanceAsync("north").ConfigureAwait(true) is not null).ConfigureAwait(true);

		await AssertLeftAsync(client, "accepted").ConfigureAwait(true);
	}

	[Fact]
	public async Task Consumer_DuplicateAndFilteredMessages_LeaveTheQueueAndAreNotDeadLettered()
	{
		await using ServiceBusClient client = new(emulator.RequireConnectionString());
		foreach ((string body, string id) in new[] { ("{\"order\":1}", "id-1"), ("{\"order\":1}", "id-1"), ("{\"order\":0}", "id-filtered"), ("{}", "id-last") })
		{
			await SendAsync(client, "duplicate", body, id).ConfigureAwait(true);
		}

		await using ServiceBusConsumerHost host = await ConsumeAsync(static options =>
		{
			options.Queue = "duplicate";
			options.Trigger.MaxConcurrency = 1;
			options.Trigger.Filter = "body.order != `0`";
		}).ConfigureAwait(true);
		await ServiceBusConsumerHost.UntilAsync(async () => await host.InstanceAsync("id-last").ConfigureAwait(true) is not null).ConfigureAwait(true);

		Assert.NotNull(await host.InstanceAsync("id-1").ConfigureAwait(true));
		Assert.Null(await host.InstanceAsync("id-filtered").ConfigureAwait(true));
		await AssertLeftAsync(client, "duplicate").ConfigureAwait(true);
	}

	[Fact]
	public async Task Consumer_RejectedMessage_GoesToTheDeadLetterQueueWithItsReason()
	{
		await using ServiceBusClient client = new(emulator.RequireConnectionString());
		await SendAsync(client, "rejected", "not json", "id-bad").ConfigureAwait(true);

		await using ServiceBusConsumerHost host = await ConsumeAsync(static options => options.Queue = "rejected").ConfigureAwait(true);
		await using ServiceBusReceiver dead = client.CreateReceiver("rejected", new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });
		ServiceBusReceivedMessage? letter = await dead.ReceiveMessageAsync(TimeSpan.FromSeconds(60), Token).ConfigureAwait(true);

		Assert.NotNull(letter);
		Assert.Equal(("id-bad", "not json", "invalid-body"), (letter.MessageId, letter.Body.ToString(), letter.DeadLetterReason));
	}

	[Fact]
	public async Task Consumer_StoreOutage_DeadLettersNothingAndLosesNothing()
	{
		await using ServiceBusClient client = new(emulator.RequireConnectionString());
		string[] ids = ["id-1", "id-2", "id-3", "id-4", "id-5"];
		foreach (string id in ids)
		{
			await SendAsync(client, "outage", "{}", id).ConfigureAwait(true);
		}

		StoreOutage outage = new() { Active = true };
		await using ServiceBusConsumerHost host = await ConsumeAsync(
			static options =>
			{
				options.Queue = "outage";
				options.Trigger.MaxConcurrency = 2;
			},
			outage).ConfigureAwait(true);
		// More failed calls than a message has tries
		await ServiceBusConsumerHost.UntilAsync(() => outage.Calls > 20).ConfigureAwait(true);
		await using ServiceBusReceiver dead = client.CreateReceiver("outage", new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });
		Assert.Null(await dead.PeekMessageAsync(cancellationToken: Token).ConfigureAwait(true));

		outage.Active = false;
		foreach (string id in ids)
		{
			await ServiceBusConsumerHost.UntilAsync(async () => await host.InstanceAsync(id).ConfigureAwait(true) is not null).ConfigureAwait(true);
		}

		await AssertLeftAsync(client, "outage").ConfigureAwait(true);
	}

	// The lock of this queue lasts 5 seconds, and the dispatch takes three times as long.
	[Fact]
	public async Task Consumer_DispatchLongerThanTheLock_KeepsTheLockAndCompletes()
	{
		await using ServiceBusClient client = new(emulator.RequireConnectionString());
		await SendAsync(client, "renewal", "{}", "id-1").ConfigureAwait(true);
		GatedProcessor processor = new();

		await using ServiceBusConsumerHost host = await ConsumeAsync(static options => options.Queue = "renewal", processor: processor).ConfigureAwait(true);
		await processor.Entered.Task.WaitAsync(TimeSpan.FromSeconds(60), Token).ConfigureAwait(true);
		await Task.Delay(TimeSpan.FromSeconds(15), Token).ConfigureAwait(true);
		processor.Settle.SetResult(new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted));

		await AssertLeftAsync(client, "renewal").ConfigureAwait(true);
		Assert.DoesNotContain("MessageLockLost", host.Log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Consumer_TopicSubscription_StartsTheWorkflow()
	{
		await using ServiceBusClient client = new(emulator.RequireConnectionString());
		await SendAsync(client, "events", "{}", "id-topic").ConfigureAwait(true);

		await using ServiceBusConsumerHost host = await ConsumeAsync(static options =>
		{
			options.Queue = "";
			options.Topic = "events";
			options.Subscription = "orders";
		}).ConfigureAwait(true);

		await ServiceBusConsumerHost.UntilAsync(async () => await host.InstanceAsync("id-topic").ConfigureAwait(true) is not null).ConfigureAwait(true);
	}

	[Fact]
	public async Task Consumer_SessionQueue_FailsToStartSayingSo()
	{
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() => ConsumeAsync(static options => options.Queue = "sessions")).ConfigureAwait(true);

		Assert.Contains("requires sessions", failure.Message, StringComparison.Ordinal);
	}

	private static async Task SendAsync(ServiceBusClient client, string destination, string body, string id)
	{
		await using ServiceBusSender sender = client.CreateSender(destination);
		ServiceBusMessage message = new(body) { MessageId = id, ContentType = "application/json" };
		message.ApplicationProperties["x-tenant"] = "north";
		await sender.SendMessageAsync(message, Token).ConfigureAwait(true);
	}

	// A completed message cannot be peeked; a locked one or one that waits can.
	private static async Task AssertLeftAsync(ServiceBusClient client, string queue)
	{
		await using ServiceBusReceiver receiver = client.CreateReceiver(queue);
		await ServiceBusConsumerHost.UntilAsync(
			async () => await receiver.PeekMessageAsync(fromSequenceNumber: 0, cancellationToken: Token).ConfigureAwait(true) is null).ConfigureAwait(true);
		await using ServiceBusReceiver dead = client.CreateReceiver(queue, new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });
		Assert.Null(await dead.PeekMessageAsync(cancellationToken: Token).ConfigureAwait(true));
	}

	private Task<ServiceBusConsumerHost> ConsumeAsync(
		Action<ServiceBusConsumerOptions> configure, StoreOutage? outage = null, IWorkflowTriggerProcessor? processor = null)
		=> ServiceBusConsumerHost.StartAsync(
			configure, ServiceBusStepsHost.Connection(emulator.RequireConnectionString()), allowPlaintext: true, processor: processor, outage: outage);
}
