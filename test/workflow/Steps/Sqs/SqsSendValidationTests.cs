// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>What a send refuses before it opens a connection.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SqsSendValidationTests
{
	[Theory]
	[InlineData("", "orders", "{}", "id-1")]
	[InlineData("events", "", "{}", "id-1")]
	// The service refuses an empty body
	[InlineData("events", "orders", "", "id-1")]
	[InlineData("events", "orders", "{}", "")]
	public async Task SendV1Async_IncompleteRequest_FailsBeforeAnyConnection(string connection, string queue, string body, string messageId)
		=> await AssertRefusedAsync(new SqsSendRequestV1(connection, queue, body, messageId), "MessageId").ConfigureAwait(true);

	[Theory]
	[InlineData("payments")]
	[InlineData("orders-other")]
	public async Task SendV1Async_QueueNotListed_FailsBeforeAnyConnection(string queue)
		=> await AssertRefusedAsync(new SqsSendRequestV1(SqsStepsHost.NAME, queue, "{}", "id-1"), "AllowedDestinations").ConfigureAwait(true);

	[Fact]
	public async Task SendV1Async_FifoQueueWithoutGroup_FailsBeforeAnyConnection()
		=> await AssertRefusedAsync(new SqsSendRequestV1(SqsStepsHost.NAME, "orders.fifo", "{}", "id-1"), "GroupId").ConfigureAwait(true);

	// The service takes a delay per message of 0 to 900 seconds, and none on a FIFO queue
	[Theory]
	[InlineData("orders", -1)]
	[InlineData("orders", 901)]
	[InlineData("orders.fifo", 1)]
	public async Task SendV1Async_DelayTheServiceCannotTake_FailsBeforeAnyConnection(string queue, int seconds)
		=> await AssertRefusedAsync(
			new SqsSendRequestV1(SqsStepsHost.NAME, queue, "{}", "id-1", "g1", Delay: TimeSpan.FromSeconds(seconds)), "Delay").ConfigureAwait(true);

	private static async Task AssertRefusedAsync(SqsSendRequestV1 request, string named)
	{
		FakeSqs sqs = new();
		using ServiceProvider provider = SqsStepsHost.Services(sqs, static options =>
		{
			options.AllowedDestinations.Add("orders");
			options.AllowedDestinations.Add("orders.fifo");
		});

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(request)).ConfigureAwait(true);

		Assert.Contains(named, failure.Message, StringComparison.Ordinal);
		Assert.Empty(sqs.Connections);
	}
}
