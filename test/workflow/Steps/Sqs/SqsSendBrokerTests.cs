// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Amazon.SQS;
using Amazon.SQS.Model;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>The send step against ElasticMQ: what arrives is what the request says.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SqsSendBrokerTests(ElasticMqFixture server) : IClassFixture<ElasticMqFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task SendV1Async_StandardQueue_TheMessageArrives()
	{
		string queue = $"orders-{Guid.NewGuid():N}";
		string url = await server.CreateQueueAsync(queue, Token).ConfigureAwait(true);
		await using ServiceProvider provider = Services();

		SqsSendResultV1 result = await provider.SendAsync(new SqsSendRequestV1(
			SqsStepsHost.NAME, queue, "{\"id\":1}", "id-1", Attributes: new Dictionary<string, string> { ["tenant"] = "a" })).ConfigureAwait(true);

		Message received = Assert.Single(await ReceiveAsync(url).ConfigureAwait(true));
		Assert.Equal((result.ServiceMessageId, "{\"id\":1}"), (received.MessageId, received.Body));
		Assert.Equal("id-1", received.MessageAttributes["goldbull-message-id"].StringValue);
		Assert.Equal("a", received.MessageAttributes["tenant"].StringValue);
		Assert.Null(result.SequenceNumber);
	}

	// A retried step sends the same message id, which a FIFO queue takes once
	[Fact]
	public async Task SendV1Async_FifoQueueSentTwice_KeepsOneMessage()
	{
		string queue = $"orders-{Guid.NewGuid():N}.fifo";
		string url = await server.CreateQueueAsync(queue, Token).ConfigureAwait(true);
		await using ServiceProvider provider = Services();
		SqsSendRequestV1 request = new(SqsStepsHost.NAME, queue, "{}", "id-1", "group-1");

		SqsSendResultV1 first = await provider.SendAsync(request).ConfigureAwait(true);
		_ = await provider.SendAsync(request).ConfigureAwait(true);

		Assert.NotNull(first.SequenceNumber);
		Message received = Assert.Single(await ReceiveAsync(url).ConfigureAwait(true));
		Assert.Equal("group-1", received.Attributes["MessageGroupId"]);
		Assert.Equal("id-1", received.Attributes["MessageDeduplicationId"]);
	}

	[Fact]
	public async Task SendV1Async_QueueThatDoesNotExist_Fails()
	{
		await using ServiceProvider provider = Services();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.SendAsync(new SqsSendRequestV1(SqsStepsHost.NAME, "orders-missing", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(SqsStepsHost.NAME, failure.Message, StringComparison.Ordinal);
	}

	// Port 1 of this machine answers nothing, so no engine is needed
	[Fact]
	public async Task SendV1Async_ServiceThatCannotBeReached_Fails()
	{
		await using ServiceProvider provider = SqsStepsHost.Services(null, Allow, SqsStepsHost.At("http://127.0.0.1:1"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.SendAsync(new SqsSendRequestV1(SqsStepsHost.NAME, "orders-1", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(SqsStepsHost.NAME, failure.Message, StringComparison.Ordinal);
	}

	private static void Allow(SqsStepOptions options)
	{
		options.AllowedDestinations.Add("orders-*");
		options.AllowPlaintext = true;
	}

	private ServiceProvider Services() => SqsStepsHost.Services(null, Allow, SqsStepsHost.At(server.RequireServiceUrl()));

	private async Task<List<Message>> ReceiveAsync(string url)
	{
		using AmazonSQSClient client = server.Client();
		ReceiveMessageResponse response = await client.ReceiveMessageAsync(
			new ReceiveMessageRequest
			{
				QueueUrl = url,
				MaxNumberOfMessages = 10,
				WaitTimeSeconds = 5,
				MessageAttributeNames = ["All"],
				MessageSystemAttributeNames = ["All"],
			},
			Token).ConfigureAwait(false);
		return response.Messages ?? [];
	}
}
