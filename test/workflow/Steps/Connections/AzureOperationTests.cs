// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Workflow.Steps.Connections.Internal;
using GoldBull.Workflow.Steps.Testing;
using GoldBull.Workflow.Testing;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>
/// The wait for a long running operation against a server on the loopback address. The shapes of the answers are those of the Azure Resource Manager
/// documentation "Track asynchronous Azure operations": <c>Azure-AsyncOperation</c> answers 200 with <c>status</c> and, on failure, <c>error</c> with
/// <c>code</c> and <c>message</c>; <c>Location</c> answers 202 while the operation runs and then the result of the operation itself.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureOperationTests
{
	private const string SECRET = "zq9secretbearer";

	private const string PATH = "subscriptions/11111111-2222-3333-4444-555555555555/providers/Microsoft.Compute/locations/westeurope/operations/abc";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("Succeeded")]
	[InlineData("Failed")]
	[InlineData("Canceled")]
	public async Task Await_AzureAsyncOperation_EndsOnAFinalState(string final)
	{
		using LoopbackServer server = new((_, number) => LoopbackServer.Response("200 OK", number < 3
			? """{"status":"InProgress"}"""
			: $$$"""{"status":"{{{final}}}","error":{"code":"Conflict","message":"Held by another"}}"""));

		AwaitAzureOperationResult result = await AwaitAsync(server, Input() with { AzureAsyncOperation = Url(server, "?api-version=2024") });

		Assert.Equal(final, result.Status);
		Assert.Equal("Conflict: Held by another", result.Error);
		Assert.Equal(3, server.Requests.Count);
		Assert.All(server.Requests, static request => Assert.StartsWith("GET /api/" + PATH + "?api-version=2024 HTTP/1.1", request, StringComparison.Ordinal));
		Assert.All(server.Requests, static request => Assert.Contains("Authorization: Bearer " + SECRET, request, StringComparison.Ordinal));
	}

	// Azure-AsyncOperation wins over Location; the first wait and the waits that follow are the ones of Retry-After
	[Fact]
	public async Task Await_Location_IsFollowedWhileItAnswersAccepted_AndHonoursRetryAfter()
	{
		using LoopbackServer server = new(static (_, number) => number < 3
			? LoopbackServer.Response("202 Accepted", "", "Retry-After: 120")
			: LoopbackServer.Response("200 OK", """{"name":"vm1"}"""));
		DateTimeOffset before = default;
		DateTimeOffset after = default;

		AwaitAzureOperationResult result = await AwaitAsync(
			server, Input() with { Location = Url(server), RetryAfterSeconds = 60, IncludeBody = true }, (start, end) => (before, after) = (start, end));

		Assert.Equal("Succeeded", result.Status);
		Assert.Equal("""{"name":"vm1"}""", result.Body);
		Assert.True(after - before >= TimeSpan.FromSeconds(300), "60 s before the first read and 120 s after each of two answers 202");
	}

	[Fact]
	public async Task Await_WithBothHeaders_FollowsAzureAsyncOperation()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", """{"status":"Succeeded"}"""));

		_ = await AwaitAsync(server, Input() with { AzureAsyncOperation = Url(server), Location = Url(server, "/other") });

		Assert.StartsWith("GET /api/" + PATH + " ", Assert.Single(server.Requests), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("201 Created", "Succeeded")]
	[InlineData("204 No Content", "Succeeded")]
	[InlineData("409 Conflict", "Failed")]
	[InlineData("500 Internal Server Error", "Failed")]
	public async Task Await_Location_TakesTheStateFromTheStatus(string answer, string expected)
	{
		using LoopbackServer server = new((_, _) => LoopbackServer.Response(answer));

		AwaitAzureOperationResult result = await AwaitAsync(server, Input() with { Location = Url(server) });

		Assert.Equal(expected, result.Status);
	}

	[Theory]
	[InlineData("https://example.com/operations/1")]
	[InlineData("http://user:password@{authority}/operations/1")]
	[InlineData("operations/1")]
	[InlineData("http://{authority}/other/1")]
	public async Task Await_AnAddressThatIsNotBelowTheConnection_IsRefusedWithoutARequest(string address)
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", """{"status":"Succeeded"}"""));
		ArgumentNullException.ThrowIfNull(address);
		string url = address.Replace("{authority}", server.Address.Authority, StringComparison.Ordinal);

		(WorkflowSnapshot state, _) = await RunAsync(server, Input() with { AzureAsyncOperation = url });

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Contains("crm", state.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(server.Requests);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("Http/Send")]
	public async Task Await_AConnectionThatDoesNotListTheStep_IsRefused(string? allowed)
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", """{"status":"Succeeded"}"""));

		(WorkflowSnapshot state, _) = await RunAsync(server, Input() with { AzureAsyncOperation = Url(server) }, allowed);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task Await_PastTheTimeout_FailsAndNamesThePathAndNotTheQuery()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", """{"status":"Updating"}"""));

		(WorkflowSnapshot state, _) = await RunAsync(
			server, Input() with { AzureAsyncOperation = Url(server, "?sig=query-part"), Timeout = TimeSpan.FromSeconds(30) });

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Contains("operations/abc", state.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.DoesNotContain("query-part", state.FailureDetails.ErrorMessage, StringComparison.Ordinal);
	}

	// The service repeats the token of the connection in a header, in the body of a final state and in the body of an error answer
	[Theory]
	[InlineData("200 OK", $$"""{"status":"Failed","error":{"code":"x","message":"token {{SECRET}}"},"echo":"{{SECRET}}"}""")]
	[InlineData("400 Bad Request", $$$"""{"error":{"code":"x","message":"the token {{{SECRET}}} is not wanted"}}""")]
	public async Task Await_AServiceThatRepeatsTheSecret_LeavesItOutOfResultFailureAndLog(string answer, string body)
	{
		using LoopbackServer server = new((_, _) => LoopbackServer.Response(answer, body, "Retry-After: " + SECRET, "X-Echo: " + SECRET));
		using RecordingProvider logs = new();

		(WorkflowSnapshot state, _) = await RunAsync(server, Input() with { AzureAsyncOperation = Url(server), IncludeBody = true }, logs: logs);

		string kept = (state.Output ?? string.Empty) + state.FailureDetails?.ErrorMessage;
		Assert.Contains("[redacted]", kept, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, kept, StringComparison.Ordinal);
		Assert.DoesNotContain(logs.Entries, static entry => entry.Contains(SECRET, StringComparison.Ordinal));
	}

	[Fact]
	public async Task Await_WithoutEitherHeader_Fails()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK"));

		(WorkflowSnapshot state, _) = await RunAsync(server, Input() with { MaxInterval = TimeSpan.FromSeconds(1), MaxAttempts = 2 });

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Contains("AzureAsyncOperation or Location", state.FailureDetails?.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(server.Requests);
	}

	// The longest wait below the first one is raised to it, and the attempt limit ends the wait
	[Fact]
	public async Task Await_PastTheAttemptLimit_Fails()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("202 Accepted"));

		(WorkflowSnapshot state, _) = await RunAsync(
			server,
			Input() with { Location = Url(server), Interval = TimeSpan.FromSeconds(5), MaxInterval = TimeSpan.FromSeconds(1), MaxAttempts = 2 });

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Equal(2, server.Requests.Count);
	}

	[Fact]
	public async Task Await_WithoutAskingForTheBody_KeepsItOutOfTheResult()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", """{"primaryKey":"a-key"}"""));

		(WorkflowSnapshot state, _) = await RunAsync(server, Input() with { Location = Url(server) });

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.DoesNotContain("a-key", state.Output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("providers")]
	public async Task Await_APathThatTheConnectionDoesNotAdmit_IsRefusedWithoutARequest(string? prefix)
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", """{"status":"Succeeded"}"""));

		(WorkflowSnapshot state, _) = await RunAsync(server, Input() with { AzureAsyncOperation = Url(server) }, prefix: prefix);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Empty(server.Requests);
	}

	// The first wait counts against the timeout and never passes it
	[Fact]
	public async Task Await_AFirstWaitLongerThanTheTimeout_IsCutToIt()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", """{"status":"Succeeded"}"""));
		TimeSpan waited = default;

		_ = await AwaitAsync(
			server,
			Input() with { AzureAsyncOperation = Url(server), RetryAfterSeconds = 86400, Timeout = TimeSpan.FromSeconds(30) },
			(start, end) => waited = end - start);

		Assert.True(waited < TimeSpan.FromMinutes(1), waited.ToString());
	}

	[Theory]
	[InlineData(0, 10)]
	[InlineData(10, 30)]
	[InlineData(30, 30)]
	[InlineData(3600, 30)]
	public void Plan_TheFirstWait_LeavesTheRestOfTheTimeout(int retryAfter, int timeout)
	{
		(TimeSpan wait, PollOptions options) = AwaitAzureOperationWorkflow.Plan(
			new AwaitAzureOperationInput { ConnectionName = "crm", RetryAfterSeconds = retryAfter, Timeout = TimeSpan.FromSeconds(timeout) });

		Assert.True(wait + options.Timeout <= TimeSpan.FromSeconds(timeout), $"{wait} + {options.Timeout}");
		Assert.True(options.Timeout >= TimeSpan.FromSeconds(1));
		Assert.Equal(TimeSpan.FromSeconds(Math.Min(retryAfter, timeout - 1)), wait);
	}

	[Theory]
	[InlineData(1, 100000, 1000, 1000)]
	[InlineData(0, 1000, 1000, 1000)]
	[InlineData(-5000, 7, 1000, 7)]
	[InlineData(5000, 7, 5000, 7)]
	public void Plan_TheIntervalAndTheAttempts_AreBounded(int intervalMilliseconds, int attempts, int expectedMilliseconds, int expectedAttempts)
	{
		(_, PollOptions options) = AwaitAzureOperationWorkflow.Plan(new AwaitAzureOperationInput
		{
			ConnectionName = "crm",
			Interval = TimeSpan.FromMilliseconds(intervalMilliseconds),
			MaxInterval = TimeSpan.Zero,
			MaxAttempts = attempts,
		});

		Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), options.Interval);
		Assert.Equal(options.Interval, options.MaxInterval);
		Assert.Equal(expectedAttempts, options.MaxAttempts);
	}

	[Fact]
	public async Task TheStepsOfTheLibrary_AreMarked()
	{
		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddConnectionSteps().AddConnectionTestWorkflow().AddAzureOperationSteps().AddAzureOperationWorkflow(),
			expectations: null,
			Ct);

		Assert.Empty(violations);
	}

	private static AwaitAzureOperationInput Input() => new() { ConnectionName = "crm" };

	private static string Url(LoopbackServer server, string suffix = "") => server.Address.AbsoluteUri + PATH + suffix;

	private static async Task<AwaitAzureOperationResult> AwaitAsync(
		LoopbackServer server, AwaitAzureOperationInput input, Action<DateTimeOffset, DateTimeOffset>? clock = null)
	{
		(WorkflowSnapshot state, (DateTimeOffset Start, DateTimeOffset End) times) = await RunAsync(server, input).ConfigureAwait(true);
		Assert.True(state.Status == WorkflowStatus.Completed, state.FailureDetails?.ErrorMessage);
		clock?.Invoke(times.Start, times.End);
		return System.Text.Json.JsonSerializer.Deserialize<AwaitAzureOperationResult>(state.Output!, System.Text.Json.JsonSerializerOptions.Web)!;
	}

	private static async Task<(WorkflowSnapshot State, (DateTimeOffset Start, DateTimeOffset End) Times)> RunAsync(
		LoopbackServer server, AwaitAzureOperationInput input, string? allowed = "Connections/*", RecordingProvider? logs = null, string? prefix = "subscriptions")
	{
		Dictionary<string, string?> settings = new()
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = server.Address.AbsoluteUri,
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Auth:Kind"] = "Bearer",
			["Connections:crm:Auth:Token"] = SECRET,
		};
		if (prefix is not null)
		{
			settings["Connections:crm:Limits:AllowedPathPrefixes:0"] = prefix;
		}

		if (allowed is not null)
		{
			settings["Connections:crm:AllowedSteps:0"] = allowed;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			builder =>
			{
				_ = builder.Services.AddConnections(configuration);
				_ = builder.AddAzureOperationSteps().AddAzureOperationWorkflow();
			},
			new WorkflowTestEnvironmentOptions
			{
				ConfigureServices = logs is null ? null : services => services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs)),
			},
			Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			DateTimeOffset start = environment.UtcNow;
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Connections/AwaitAzureOperation", "V1", input, Ct).ConfigureAwait(true);
			WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
			return (state, (start, environment.UtcNow));
		}
	}

	private sealed class RecordingProvider : ILoggerProvider
	{
		public ConcurrentQueue<string> Entries { get; } = new();

		public ILogger CreateLogger(string categoryName) => new Logger(Entries);

		public void Dispose()
		{
			// Holds nothing to release
		}

		private sealed class Logger(ConcurrentQueue<string> entries) : ILogger
		{
			public IDisposable? BeginScope<TState>(TState state)
				where TState : notnull => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
				entries.Enqueue(formatter(state, exception) + " " + exception);
		}
	}
}
