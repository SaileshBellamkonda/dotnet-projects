// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using static GoldBull.Workflow.Steps.Rest.RestStepsServer;

namespace GoldBull.Workflow.Steps.Rest;

// What a status means by default and by the errors mapping, and the rule that a write nothing recognises is never sent twice.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestOperationFailureTests
{
	private const string MARKER = "zq9markersecret";

	[Theory]
	[InlineData("400 Bad Request", false)]
	[InlineData("401 Unauthorized", false)]
	[InlineData("404 Not Found", false)]
	[InlineData("302 Found", false)]
	[InlineData("408 Request Timeout", true)]
	[InlineData("429 Too Many Requests", true)]
	[InlineData("500 Internal Server Error", true)]
	[InlineData("503 Service Unavailable", true)]
	public async Task Run_UnmappedStatusOfARead_IsTransientOrFinal(string status, bool transient)
	{
		using RestStepsHost host = new();
		host.Server.Respond = _ => Answer("""{"error":"text of the service"}""", status);

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => host.RunAsync(Get())).ConfigureAwait(true);

		Assert.Equal(transient ? typeof(RestOperationTransientException) : typeof(RestOperationException), failure.GetType());
		Assert.Equal(transient ? FailureCategory.Transient : FailureCategory.CallerOrConfig, FailureDetails.FromException(failure).Category);
		Assert.Contains("crm/op", failure.Message, StringComparison.Ordinal);
		Assert.Contains(status[..3], failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("text of the service", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("POST", true, null)]
	[InlineData("POST", false, "k1")]
	[InlineData("DELETE", true, null)]
	public async Task Run_RepeatableWrite_FailsAsAReadDoes(string method, bool idempotent, string? key)
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => Answer("{}", "503 Service Unavailable");
		RestOperationDefinition operation = new() { Method = method, Path = "v1", Idempotent = idempotent, IdempotencyHeader = key is null ? null : "Idempotency-Key" };

		RestOperationTransientException failure = await Assert.ThrowsAsync<RestOperationTransientException>(() => host.RunAsync(operation, key: key)).ConfigureAwait(true);

		Assert.Equal(503, failure.Status);
	}

	[Theory]
	[InlineData("503 Service Unavailable", null)]
	[InlineData("429 Too Many Requests", null)]
	[InlineData("400 Bad Request", null)]
	[InlineData("503 Service Unavailable", "retry")]
	public async Task Run_KeylessWriteThatFails_IsNotRetriable(string status, string? mapped)
	{
		using RestStepsHost host = new();
		host.Server.Respond = _ => Answer("{}", status);
		RestOperationDefinition operation = new()
		{
			Method = "POST",
			Path = "v1",
			IdempotencyHeader = "Idempotency-Key",
			Errors = mapped is null ? null : new Dictionary<string, RestErrorMapping> { ["500-599"] = new() { Outcome = RestErrorOutcome.Retry } },
		};

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(operation)).ConfigureAwait(true);

		AssertNotRetriable(failure, FailureCategory.CallerOrConfig);
		Assert.Single(host.Server.Requests);
	}

	[Fact]
	public async Task Run_MessageExpressionThatFailsOnTheBody_LeavesTheOutcomeOfTheStatus()
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => Answer("""{"error":"text of the service"}""", "503 Service Unavailable");
		RestOperationDefinition operation = new()
		{
			Method = "GET",
			Path = "v1",
			Errors = new Dictionary<string, RestErrorMapping> { ["503"] = new() { Outcome = RestErrorOutcome.Retry, Message = "abs(error)" } },
		};

		RestOperationTransientException failure = await Assert.ThrowsAsync<RestOperationTransientException>(() => host.RunAsync(operation)).ConfigureAwait(true);

		Assert.Equal(503, failure.Status);
	}

	[Fact]
	public async Task Run_BodyExpressionThatFailsOnTheArguments_IsFinalAndSendsNothing()
	{
		using RestStepsHost host = new();
		RestOperationDefinition operation = new() { Method = "POST", Path = "v1", Body = "abs(name)" };

		RestOperationException failure = await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(operation, new { name = MARKER })).ConfigureAwait(true);

		Assert.Contains("body expression", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, failure.Message, StringComparison.Ordinal);
		Assert.Empty(host.Server.Requests);
	}

	[Fact]
	public async Task Run_KeylessWriteWhoseConnectionBreaks_IsNotRetriable()
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => null;

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(Post())).ConfigureAwait(true);

		AssertNotRetriable(failure, FailureCategory.Transient);
	}

	[Fact]
	public async Task Run_KeylessWriteThatTimesOut_IsNotRetriable()
	{
		using RestStepsHost host = new(("Timeout", "00:00:01"));
		host.Server.Delay = TimeSpan.FromSeconds(30);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(Post())).ConfigureAwait(true);

		AssertNotRetriable(failure, FailureCategory.Transient);
	}

	[Fact]
	public async Task Run_KeylessWriteCancelledAfterTheSend_IsNotRetriable()
	{
		using RestStepsHost host = new();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		host.Server.Delay = TimeSpan.FromSeconds(30);
		host.Server.Respond = static _ => null;
		Task<System.Text.Json.Nodes.JsonNode> run = host.RunUntilAsync(Post(), cancel.Token);
		while (host.Server.Requests.IsEmpty && !run.IsCompleted)
		{
			await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		await cancel.CancelAsync().ConfigureAwait(true);

		AssertNotRetriable(await Assert.ThrowsAsync<StepFailureException>(() => run).ConfigureAwait(true), FailureCategory.Transient);
	}

	[Fact]
	public async Task Run_ReadCancelledAfterTheSend_IsCancelled()
	{
		using RestStepsHost host = new();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		host.Server.Delay = TimeSpan.FromSeconds(30);
		Task<System.Text.Json.Nodes.JsonNode> run = host.RunUntilAsync(Get(), cancel.Token);
		while (host.Server.Requests.IsEmpty && !run.IsCompleted)
		{
			await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		await cancel.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run).ConfigureAwait(true);
	}

	[Fact]
	public async Task Run_ReadWhoseConnectionBreaks_IsTransient()
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => null;

		await Assert.ThrowsAsync<RestOperationTransientException>(() => host.RunAsync(Get())).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("404 Not Found", null)]
	[InlineData("409 Conflict", "no such thing")]
	[InlineData("410 Gone", "")]
	public async Task Run_MappedStatus_TakesTheNarrowerEntry(string status, string? message)
	{
		using RestStepsHost host = new();
		host.Server.Respond = _ => Answer("""{"error":{"text":"no such thing"}}""", status);
		RestOperationDefinition operation = Get() with
		{
			Errors = new Dictionary<string, RestErrorMapping>
			{
				["400-499"] = new() { Outcome = RestErrorOutcome.Fail, Message = "error.text" },
				["404"] = new() { Outcome = RestErrorOutcome.Empty },
				["410"] = new() { Outcome = RestErrorOutcome.Fail },
			},
		};

		if (message is null)
		{
			System.Text.Json.Nodes.JsonNode result = await host.RunAsync(operation);
			Assert.Equal("""{"status":404,"body":null,"pages":1,"truncated":false}""", result.ToJsonString());
			return;
		}

		RestOperationException failure = await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(operation)).ConfigureAwait(true);
		Assert.Equal(message.Length > 0, failure.Message.Contains("no such thing", StringComparison.Ordinal));
	}

	[Fact]
	public async Task Run_StatusMappedToRetry_IsTransient()
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => Answer("{}", "409 Conflict");
		RestOperationDefinition operation = Get() with { Errors = new Dictionary<string, RestErrorMapping> { ["409"] = new() { Outcome = RestErrorOutcome.Retry } } };

		await Assert.ThrowsAsync<RestOperationTransientException>(() => host.RunAsync(operation)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Run_ServiceMessage_IsCappedAndRedacted()
	{
		using RestStepsHost host = new(("Auth:Kind", "Bearer"), ("Auth:Token", MARKER), (":Test:Unused", "x"));
		host.Server.Respond = static _ => Answer($$"""{"m":"{{MARKER}} {{new string('a', 600)}}"}""", "400 Bad Request");
		RestOperationDefinition operation = Get() with { Errors = new Dictionary<string, RestErrorMapping> { ["400"] = new() { Outcome = RestErrorOutcome.Fail, Message = "m" } } };

		RestOperationException failure = await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(operation)).ConfigureAwait(true);

		Assert.DoesNotContain(MARKER, failure.ToString(), StringComparison.Ordinal);
		Assert.Contains(new string('a', 400), failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(new string('a', 501), failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Run_ErrorBodyOverTheSizeSetting_IsMappedByItsStatus()
	{
		using RestStepsHost host = new(("MaxResponseBytes", "100"));
		host.Server.Respond = static _ => Answer($"\"{new string('a', 200)}\"", "404 Not Found");
		RestOperationDefinition operation = Get() with { Errors = new Dictionary<string, RestErrorMapping> { ["404"] = new() { Outcome = RestErrorOutcome.Empty } } };

		Assert.Equal(404, (await host.RunAsync(operation))["status"]!.GetValue<int>());
	}

	private static RestOperationDefinition Get() => new() { Method = "GET", Path = "v1" };

	private static RestOperationDefinition Post() => new() { Method = "POST", Path = "v1" };

	private static void AssertNotRetriable(StepFailureException failure, FailureCategory category)
	{
		FailureDetails details = Assert.IsType<FailureDetails>(failure.FailureDetails);
		Assert.True(details.IsNonRetriable);
		Assert.Equal(typeof(RestOperationException).FullName, details.ErrorType);
		Assert.Equal(category, details.Category);
	}
}
