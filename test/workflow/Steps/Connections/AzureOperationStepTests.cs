// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Connections.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>One read of an operation: what each answer of the service gives, and which failures are worth another attempt.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureOperationStepTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("200 OK", "not json", false)]
	[InlineData("200 OK", "[1]", false)]
	[InlineData("200 OK", """{"status":1}""", false)]
	[InlineData("200 OK", "{}", false)]
	[InlineData("302 Found", "", true)]
	[InlineData("401 Unauthorized", "who", true)]
	[InlineData("403 Forbidden", "", true)]
	[InlineData("404 Not Found", "not yet", false)]
	[InlineData("429 Too Many Requests", "", false)]
	public async Task Get_AnAnswerWithoutAState_FailsForGoodOrForAnotherAttempt(string status, string body, bool final)
	{
		using LoopbackServer server = new((_, _) => LoopbackServer.Response(status, body));
		await using ServiceProvider services = Services(server);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(services, server));

		Assert.Equal(final, exception.FailureDetails?.IsNonRetriable ?? false);
		Assert.Contains("status", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("404 Not Found", false)]
	[InlineData("503 Service Unavailable", false)]
	[InlineData("403 Forbidden", true)]
	public async Task Get_ALocationThatTellsNothingOfTheOperation_Fails(string status, bool final)
	{
		using LoopbackServer server = new((_, _) => LoopbackServer.Response(status));
		await using ServiceProvider services = Services(server);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(services, server, fromLocation: true));

		Assert.Equal(final, exception.FailureDetails?.IsNonRetriable ?? false);
	}

	[Theory]
	[InlineData("""{"status":"failed"}""", null)]
	[InlineData("""{"status":"Failed","error":"text"}""", null)]
	[InlineData("""{"status":"Failed","error":{}}""", null)]
	[InlineData("""{"status":"Failed","error":{"code":7,"message":"only this"}}""", "only this")]
	public async Task Get_AFailedOperation_TakesTheErrorThatIsThere(string body, string? expected)
	{
		using LoopbackServer server = new((_, _) => LoopbackServer.Response("200 OK", body));
		await using ServiceProvider services = Services(server);

		AzureOperationState state = await ReadAsync(services, server);

		Assert.Equal(("Failed", expected), (state.Status, state.Error));
	}

	[Theory]
	[InlineData("500 Internal Server Error", "oops", "status 500")]
	[InlineData("400 Bad Request", """{"error":{"code":"Bad"}}""", "Bad")]
	public async Task Get_ALocationThatFailed_NamesTheError(string status, string body, string expected)
	{
		using LoopbackServer server = new((_, _) => LoopbackServer.Response(status, body));
		await using ServiceProvider services = Services(server);

		AzureOperationState state = await ReadAsync(services, server, fromLocation: true);

		Assert.Equal(("Failed", expected), (state.Status, state.Error));
	}

	// A body above 32 KiB of characters is cut, and never between the two halves of a surrogate pair
	[Theory]
	[InlineData(40000, "", 32768)]
	[InlineData(32767, "\U0001F600tail", 32767)]
	public async Task Get_ALongBody_IsCutAndMarked(int letters, string tail, int kept)
	{
		string body = new string('a', letters) + tail;
		using LoopbackServer server = new((_, _) => LoopbackServer.Response("200 OK", body));
		await using ServiceProvider services = Services(server);

		AzureOperationState state = await ReadAsync(services, server, fromLocation: true, includeBody: true);

		Assert.True(state.Truncated);
		Assert.Equal(kept, state.Body!.Length);
	}

	// Retry-After is a number of seconds or an HTTP date; a wait of more than an hour is cut to one
	[Theory]
	[InlineData("30", 30)]
	[InlineData("0", null)]
	[InlineData("86400", 3600)]
	[InlineData("Wed, 01 Jan 2020 00:00:00 GMT", null)]
	[InlineData("Fri, 01 Jan 2100 00:00:00 GMT", 3600)]
	[InlineData("soon", null)]
	public async Task Get_RetryAfter_IsReadWithinBounds(string header, int? seconds)
	{
		using LoopbackServer server = new((_, _) => LoopbackServer.Response("202 Accepted", "", "Retry-After: " + header));
		await using ServiceProvider services = Services(server);

		AzureOperationState state = await ReadAsync(services, server, fromLocation: true);

		Assert.Equal("InProgress", state.Status);
		Assert.Equal(seconds, (int?)state.RetryAfter?.TotalSeconds);
	}

	// The path prefixes of the connection are what keeps the step from reading anything the identity can
	[Theory]
	[InlineData(null)]
	[InlineData("/")]
	public async Task Get_AConnectionThatLimitsNoPath_IsRefusedWithoutARequest(string? prefix)
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", """{"status":"Succeeded"}"""));
		await using ServiceProvider services = Services(
			server, more: ("Connections:crm:Limits:AllowedPathPrefixes:0", prefix));

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(services, server));

		Assert.True(exception.FailureDetails!.IsNonRetriable);
		Assert.Contains("AllowedPathPrefixes", exception.Message, StringComparison.Ordinal);
		Assert.Empty(server.Requests);
	}

	// A result of an operation can hold keys, and everything a step returns or fails with is kept in the history
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Get_TheBody_IsReturnedOnlyWhenAskedFor(bool includeBody)
	{
		const string BODY = """{"status":"Succeeded","properties":{"primaryKey":"a-key"}}""";
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", BODY));
		await using ServiceProvider services = Services(server);

		AzureOperationState state = await ReadAsync(services, server, includeBody: includeBody);

		Assert.Equal(includeBody ? BODY : null, state.Body);
		Assert.False(state.Truncated);
	}

	[Theory]
	[InlineData("200 OK")]
	[InlineData("404 Not Found")]
	public async Task Get_AnAnswerWithoutAState_DoesNotQuoteItsBody(string status)
	{
		using LoopbackServer server = new((_, _) => LoopbackServer.Response(status, """{"primaryKey":"a-key"}"""));
		await using ServiceProvider services = Services(server);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(services, server));

		Assert.DoesNotContain("a-key", exception.Message, StringComparison.Ordinal);
	}

	// A date less than a second ahead would otherwise ask for a wait that is shorter than the shortest one
	[Fact]
	public async Task Get_ARetryAfterBelowASecond_IsRaisedToOne()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("202 Accepted", "", "Retry-After: Wed, 01 Jan 2031 00:00:01 GMT"));
		await using ServiceProvider services = Services(server, clock: new FixedClock(new DateTimeOffset(2031, 1, 1, 0, 0, 0, 500, TimeSpan.Zero)));

		AzureOperationState state = await ReadAsync(services, server, fromLocation: true);

		Assert.Equal(TimeSpan.FromSeconds(1), state.RetryAfter);
	}

	[Fact]
	public async Task Get_AConnectionThatIsNotThere_FailsForGood()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK"));
		await using ServiceProvider services = Services(server);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => services.GetRequiredService<IAzureOperationSteps>()
			.GetAzureOperationV1Async(new GetAzureOperationRequest { ConnectionName = "none", OperationUrl = server.Address.AbsoluteUri }, context: null, Ct));

		Assert.True(exception.FailureDetails!.IsNonRetriable);
	}

	[Fact]
	public async Task Get_AConnectionWithASettingThatCannotBeUsed_FailsForGood()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK"));
		await using ServiceProvider services = Services(server, more: ("Connections:crm:Retry:Unknown", "1"));

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(services, server));

		Assert.True(exception.FailureDetails!.IsNonRetriable);
		Assert.Empty(server.Requests);
	}

	// The server takes the request and closes the connection without an answer
	[Fact]
	public async Task Get_AServiceThatGivesNoAnswer_IsWorthAnotherAttempt()
	{
		using LoopbackServer server = new(static (_, _) => string.Empty);
		await using ServiceProvider services = Services(server);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(services, server));

		Assert.False(exception.FailureDetails?.IsNonRetriable ?? false);
		Assert.Contains("crm", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Get_ASourceThatCannotReadASecret_IsWorthAnotherAttempt()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK"));
		await using ServiceProvider services = Services(server);
		AzureOperationSteps steps = new(
			new UnreadableSource(),
			services.GetRequiredService<IConnectionHttpClientProvider>(),
			services.GetRequiredService<IConnectionRedactor>(),
			TimeProvider.System);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => steps.GetAzureOperationV1Async(
			new GetAzureOperationRequest { ConnectionName = "crm", OperationUrl = server.Address.AbsoluteUri + "operations/1" },
			context: null,
			Ct));

		Assert.False(exception.FailureDetails?.IsNonRetriable ?? false);
		_ = Assert.IsType<ConnectionException>(exception.InnerException);
		Assert.Empty(server.Requests);
	}

	// A step that is cancelled while the service answers ends as cancelled, not as a failure of the step
	[Fact]
	public async Task Get_ACancellationWhileTheServiceAnswers_IsNotAFailureOfTheStep()
	{
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		using LoopbackServer server = new((_, _) =>
		{
			cancel.Cancel();
			return string.Empty;
		});
		await using ServiceProvider services = Services(server);

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => services.GetRequiredService<IAzureOperationSteps>().GetAzureOperationV1Async(
			new GetAzureOperationRequest { ConnectionName = "crm", OperationUrl = server.Address.AbsoluteUri + "operations/1" },
			context: null,
			cancel.Token));
	}

	// A base address without a last slash is a directory all the same
	[Fact]
	public async Task Get_BelowABaseAddressWithoutASlash_IsSent()
	{
		using LoopbackServer server = new(static (_, _) => LoopbackServer.Response("200 OK", """{"status":"Succeeded"}"""));
		await using ServiceProvider services = Services(server, server.Address.AbsoluteUri.TrimEnd('/'));

		AzureOperationState state = await ReadAsync(services, server);

		Assert.Equal("Succeeded", state.Status);
		Assert.StartsWith("GET /api/operations/1 ", Assert.Single(server.Requests), StringComparison.Ordinal);
	}

	private static Task<AzureOperationState> ReadAsync(ServiceProvider services, LoopbackServer server, bool fromLocation = false, bool includeBody = false) =>
		services.GetRequiredService<IAzureOperationSteps>().GetAzureOperationV1Async(
			new GetAzureOperationRequest { ConnectionName = "crm", OperationUrl = server.Address.AbsoluteUri + "operations/1", FromLocation = fromLocation, IncludeBody = includeBody },
			context: null,
			Ct);

	private static ServiceProvider Services(LoopbackServer server, string? baseAddress = null, (string Key, string? Value)? more = null, TimeProvider? clock = null)
	{
		Dictionary<string, string?> settings = new()
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = baseAddress ?? server.Address.AbsoluteUri,
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Retry:MaxRetries"] = "0",
			["Connections:crm:AllowedSteps:0"] = "Connections/GetAzureOperation",
			["Connections:crm:Limits:AllowedPathPrefixes:0"] = "operations",
		};
		if (more is { } added)
		{
			settings[added.Key] = added.Value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
		ServiceCollection services = [];
		_ = services.AddConnections(configuration);
		_ = services.AddSingleton(clock ?? TimeProvider.System);
		_ = services.AddSingleton<IAzureOperationSteps>(static provider => new AzureOperationSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<TimeProvider>()));
		return services.BuildServiceProvider();
	}

	private sealed class FixedClock(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	private sealed class UnreadableSource : IConnectionSource
	{
		public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken) =>
			ValueTask.FromException<ConnectionDefinition?>(new ConnectionException(name, ConnectionFailureReason.SecretUnavailable));
	}
}
