// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>
/// The send step with the client of the AWS SDK against a server on this machine. A request has to reach the service of the connection and the
/// queue that the allow list was asked about, whatever address the service gives for that queue.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SqsSendServiceTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task SendV1Async_QueueAddressOnAnotherHost_GoesToTheConnectionOnly()
	{
		using FakeSqsServer service = new();
		using FakeSqsServer other = new();
		service.QueueUrl = $"{other.Url}/000000000000/orders";
		await using ServiceProvider provider = Services(service);

		_ = await provider.SendAsync(Request()).ConfigureAwait(true);

		Assert.Empty(other.Calls);
		Assert.Equal(["GetQueueUrl", "SendMessage"], service.Calls.Select(static call => call.Operation));
		Assert.Equal($"{service.Url}/000000000000/orders", (string?)service.Calls.Last().Body!["QueueUrl"]);
	}

	// The path says which queue: an answer that names another one is not used
	[Theory]
	[InlineData("/000000000000/payments")]
	[InlineData("/000000000000/orders-old")]
	[InlineData("/000000000000/old-orders")]
	[InlineData("/000000000000/orders/")]
	[InlineData("/000000000000/orders/../payments")]
	[InlineData("/000000000000/orders/%2e%2e/payments")]
	[InlineData("/000000000000/payments?queue=/orders")]
	[InlineData("/000000000000/payments#/orders")]
	public async Task SendV1Async_AddressOfAnotherQueue_SendsNothing(string path)
	{
		using FakeSqsServer service = new();
		service.QueueUrl = service.Url + path;
		await using ServiceProvider provider = Services(service);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(Request())).ConfigureAwait(true);

		Assert.Contains("another queue", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(service.Calls, static call => call.Operation == "SendMessage");
	}

	// A redirect would take the signed message to a host that the connection does not name
	[Fact]
	public async Task SendV1Async_Redirect_IsNotFollowed()
	{
		using FakeSqsServer service = new();
		using FakeSqsServer other = new();
		service.Answer = operation => operation == "SendMessage" ? (307, "{}", other.Url + "/") : null;
		await using ServiceProvider provider = Services(service);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(Request())).ConfigureAwait(true);

		Assert.Empty(other.Calls);
	}

	[Fact]
	public async Task SendV1Async_StandardQueue_SendsTheIdTheAttributesAndTheDelay()
	{
		using FakeSqsServer service = new();
		await using ServiceProvider provider = Services(service);

		SqsSendResultV1 result = await provider.SendAsync(Request() with
		{
			Attributes = new Dictionary<string, string> { ["tenant"] = "a", ["goldbull-message-id"] = "other" },
			Delay = TimeSpan.FromSeconds(30),
		}).ConfigureAwait(true);

		JsonNode sent = service.Calls.Last().Body!;
		Assert.Equal("service-1", result.ServiceMessageId);
		Assert.Equal("id-1", (string?)sent["MessageAttributes"]!["goldbull-message-id"]!["StringValue"]);
		Assert.Equal("a", (string?)sent["MessageAttributes"]!["tenant"]!["StringValue"]);
		Assert.Equal(30, (int)sent["DelaySeconds"]!);
		Assert.Null(sent["MessageDeduplicationId"]);
	}

	[Fact]
	public async Task SendV1Async_FifoQueue_SendsTheGroupAndTheIdForDeduplication()
	{
		using FakeSqsServer service = new();
		await using ServiceProvider provider = Services(service);

		_ = await provider.SendAsync(new SqsSendRequestV1(SqsStepsHost.NAME, "orders.fifo", "{}", "id-1", "group-1")).ConfigureAwait(true);

		JsonNode sent = service.Calls.Last().Body!;
		Assert.Equal(("group-1", "id-1"), ((string?)sent["MessageGroupId"], (string?)sent["MessageDeduplicationId"]));
	}

	[Fact]
	public async Task SendV1Async_AnswerWithoutAMessageId_Fails()
	{
		using FakeSqsServer service = new() { Answer = static operation => operation == "SendMessage" ? (200, "{}", null) : null };
		await using ServiceProvider provider = Services(service);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(Request())).ConfigureAwait(true);

		Assert.Contains("message id", failure.Message, StringComparison.Ordinal);
	}

	// The errors of the protocol, with a key in their text as a service could repeat it
	[Theory]
	[InlineData(400, "com.amazonaws.sqs#QueueDoesNotExist", "Queue")]
	[InlineData(400, "com.amazonaws.sqs#InvalidMessageContents", "InvalidMessageContents")]
	[InlineData(403, "com.amazonaws.sqs#AccessDeniedException", "refused the access")]
	public async Task SendV1Async_ServiceRefuses_SaysWhyWithoutTheKey(int status, string type, string named)
	{
		string error = $$"""{"__type":"{{type}}","message":"Refused for {{SqsStepsHost.SECRET_KEY}}"}""";
		using FakeSqsServer service = new() { Answer = _ => (status, error, null) };
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = Services(service, log);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(Request())).ConfigureAwait(true);

		Assert.Contains(named, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SqsStepsHost.SECRET_KEY, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(SqsStepsHost.SECRET_KEY, log.Text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TestAsync_ServiceAnswersAndThenRefuses_ReportsBoth()
	{
		using FakeSqsServer service = new();
		await using ServiceProvider provider = Services(service);
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "sqs");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(SqsStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult accepted = await tester.TestAsync(connection, Token).ConfigureAwait(true);
		service.Answer = static _ => (403, """{"__type":"com.amazonaws.sqs#AccessDeniedException"}""", null);
		ConnectionTestResult refused = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.True(accepted.Succeeded);
		Assert.Equal("ListQueues", service.Calls.First().Operation);
		Assert.Equal(ConnectionFailureReason.Unauthorized, refused.Reason);
	}

	private static SqsSendRequestV1 Request() => new(SqsStepsHost.NAME, "orders", "{}", "id-1");

	private static ServiceProvider Services(FakeSqsServer service, RecordingLoggerFactory? log = null)
		=> SqsStepsHost.Services(
			null,
			static options =>
			{
				options.AllowedDestinations.Add("orders*");
				options.AllowPlaintext = true;
			},
			SqsStepsHost.At(service.Url),
			log);
}
