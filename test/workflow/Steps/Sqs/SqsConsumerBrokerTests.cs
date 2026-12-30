// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Amazon.SQS;
using Amazon.SQS.Model;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>The consumer against ElasticMQ, with the real processor over the in-memory store.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The disposal of a test object may resume anywhere.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SqsConsumerBrokerTests(ElasticMqFixture server) : IClassFixture<ElasticMqFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Consumer_AcceptedAndDuplicateMessages_StartOneWorkflowAndLeaveTheQueue()
	{
		(string queue, string url) = await QueueAsync().ConfigureAwait(true);
		await SendAsync(url, "{\"order\":1}", "id-1").ConfigureAwait(true);
		await SendAsync(url, "{\"order\":1}", "id-1").ConfigureAwait(true);
		await SendAsync(url, "{}", "id-last").ConfigureAwait(true);

		await using SqsConsumerHost host = await ConsumeAsync(queue).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(async () => await host.InstanceAsync("id-last").ConfigureAwait(true) is not null).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(async () => await CountAsync(url).ConfigureAwait(true) == 0).ConfigureAwait(true);

		Assert.NotNull(await host.InstanceAsync("id-1").ConfigureAwait(true));
	}

	// A message without the attribute is known by the id the service gave it
	[Fact]
	public async Task Consumer_MessageWithoutTheIdAttribute_UsesTheIdOfTheService()
	{
		(string queue, string url) = await QueueAsync().ConfigureAwait(true);
		string id = await SendAsync(url, "{}", messageId: null).ConfigureAwait(true);

		await using SqsConsumerHost host = await ConsumeAsync(queue).ConfigureAwait(true);

		await SqsConsumerHost.UntilAsync(async () => await host.InstanceAsync(id).ConfigureAwait(true) is not null).ConfigureAwait(true);
	}

	[Fact]
	public async Task Consumer_StoreOutage_HoldsAndLosesNothing()
	{
		StoreOutage outage = new() { Active = true };
		(string queue, string url) = await QueueAsync().ConfigureAwait(true);
		for (int index = 1; index <= 3; index++)
		{
			await SendAsync(url, "{}", $"id-{index}").ConfigureAwait(true);
		}

		await using SqsConsumerHost host = await ConsumeAsync(
			queue, static options => (options.Trigger.MaxConcurrency, options.VisibilityTimeout) = (2, TimeSpan.FromSeconds(2)), outage: outage)
			.ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => outage.Calls > 20).ConfigureAwait(true);

		// Longer than the visibility: the held messages stay invisible, the third was never taken
		await Task.Delay(TimeSpan.FromSeconds(4), Token).ConfigureAwait(true);
		Assert.Equal((1, 2), await CountsAsync(url).ConfigureAwait(true));
		outage.Active = false;

		await SqsConsumerHost.UntilAsync(async () => await CountAsync(url).ConfigureAwait(true) == 0).ConfigureAwait(true);
		for (int index = 1; index <= 3; index++)
		{
			Assert.NotNull(await host.InstanceAsync($"id-{index}").ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task Consumer_DispatchLongerThanTheVisibility_ReceivesTheMessageOnce()
	{
		(string queue, string url) = await QueueAsync().ConfigureAwait(true);
		await SendAsync(url, "{}", "id-1").ConfigureAwait(true);
		ScriptedProcessor processor = new();
		await using SqsConsumerHost host = await ConsumeAsync(
			queue, static options => options.VisibilityTimeout = TimeSpan.FromSeconds(2), processor: processor).ConfigureAwait(true);
		await SqsConsumerHost.UntilAsync(() => !processor.Received.IsEmpty).ConfigureAwait(true);

		await Task.Delay(TimeSpan.FromSeconds(7), Token).ConfigureAwait(true);
		Assert.Single(processor.Received);
		processor.Settle("id-1");

		await SqsConsumerHost.UntilAsync(async () => await CountAsync(url).ConfigureAwait(true) == 0).ConfigureAwait(true);
		Assert.Single(processor.Received);
	}

	private async Task<(string Queue, string Url)> QueueAsync()
	{
		string queue = $"orders-{Guid.NewGuid():N}";
		return (queue, await server.CreateQueueAsync(queue, Token).ConfigureAwait(false));
	}

	private Task<SqsConsumerHost> ConsumeAsync(
		string queue, Action<SqsConsumerOptions>? configure = null, IWorkflowTriggerProcessor? processor = null, StoreOutage? outage = null)
		=> SqsConsumerHost.StartAsync(
			options =>
			{
				options.Queue = queue;
				configure?.Invoke(options);
			},
			SqsStepsHost.At(server.RequireServiceUrl()),
			allowPlaintext: true,
			processor: processor,
			outage: outage);

	private async Task<string> SendAsync(string url, string body, string? messageId)
	{
		using AmazonSQSClient client = server.Client();
		SendMessageRequest request = new() { QueueUrl = url, MessageBody = body };
		if (messageId is not null)
		{
			request.MessageAttributes = new() { ["goldbull-message-id"] = new() { DataType = "String", StringValue = messageId } };
		}

		return (await client.SendMessageAsync(request, Token).ConfigureAwait(false)).MessageId;
	}

	// The messages that wait and those that are invisible
	private async Task<(int Waiting, int Invisible)> CountsAsync(string url)
	{
		using AmazonSQSClient client = server.Client();
		GetQueueAttributesResponse response = await client.GetQueueAttributesAsync(url, ["All"], Token).ConfigureAwait(false);
		return (response.ApproximateNumberOfMessages, response.ApproximateNumberOfMessagesNotVisible);
	}

	private async Task<int> CountAsync(string url)
	{
		(int waiting, int invisible) = await CountsAsync(url).ConfigureAwait(false);
		return waiting + invisible;
	}
}
