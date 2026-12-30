// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Amazon.SQS.Model;

using GoldBull.Workflow.Steps.Sqs.Internal;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>What the client of the AWS SDK puts on the wire for a dead letter.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SqsDeadLetterTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task DeadLetterAsync_StandardQueue_KeepsTheBodyAndTheAttributesAndAddsTheReason()
	{
		using MemoryStream binary = new([1, 2, 3]);
		Dictionary<string, MessageAttributeValue> attributes = new()
		{
			["number"] = new() { DataType = "Number", StringValue = "7" },
			["binary"] = new() { DataType = "Binary", BinaryValue = binary },
		};

		JsonNode sent = await SendAsync("orders-dead", attributes).ConfigureAwait(true);

		Assert.Equal("not json", (string?)sent["MessageBody"]);
		Assert.Equal("Number", (string?)sent["MessageAttributes"]!["number"]!["DataType"]);
		Assert.Equal("AQID", (string?)sent["MessageAttributes"]!["binary"]!["BinaryValue"]);
		Assert.Equal("invalid-body", (string?)sent["MessageAttributes"]!["goldbull-dead-letter-reason"]!["StringValue"]);
		Assert.Null(sent["MessageGroupId"]);
		Assert.Null(sent["MessageDeduplicationId"]);
	}

	// The group keeps the dead letter in its group, and the id of the received message stores a repeat once
	[Fact]
	public async Task DeadLetterAsync_FifoQueue_SendsTheGroupAndTheIdOfTheReceivedMessage()
	{
		JsonNode sent = await SendAsync("orders-dead.fifo", []).ConfigureAwait(true);

		Assert.Equal(("group-1", "service-9"), ((string?)sent["MessageGroupId"], (string?)sent["MessageDeduplicationId"]));
	}

	// Ten is the most the service takes: an eleventh would have it refused every time
	[Fact]
	public async Task DeadLetterAsync_TenAttributes_SendsTheMessageAsItIs()
	{
		Dictionary<string, MessageAttributeValue> attributes = Enumerable.Range(0, 10)
			.ToDictionary(static index => $"a{index}", static index => new MessageAttributeValue { DataType = "String", StringValue = "x" });

		JsonNode sent = await SendAsync("orders-dead", attributes).ConfigureAwait(true);

		Assert.Equal(10, sent["MessageAttributes"]!.AsObject().Count);
		Assert.Null(sent["MessageAttributes"]!["goldbull-dead-letter-reason"]);
	}

	private static async Task<JsonNode> SendAsync(string queue, Dictionary<string, MessageAttributeValue> attributes)
	{
		using FakeSqsServer service = new();
		using SqsClientLink link = new(new SqsConnectionSettings { ServiceUrl = service.Url, Region = "elasticmq", AccessKeyId = "test", SecretAccessKey = "test" });
		SqsDelivery delivery = new()
		{
			ReceiptHandle = "handle",
			ServiceMessageId = "service-9",
			Body = "not json",
			Attributes = attributes,
			GroupId = "group-1",
			Message = new WorkflowTriggerMessage("id-1", Subject: null, ContentType: null, default, new Dictionary<string, string>(), SentAt: null),
		};

		await link.DeadLetterAsync($"{service.Url}/000000000000/{queue}", delivery, "invalid-body", Token).ConfigureAwait(false);

		return service.Calls.Single().Body!;
	}
}
