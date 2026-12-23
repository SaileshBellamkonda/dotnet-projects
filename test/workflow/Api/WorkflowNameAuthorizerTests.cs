// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Text.Encodings.Web;

using GoldBull.Workflow.Api.Configuration;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests which workflow names a caller may see: the default, the claim authorizer, static API keys and database API keys.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: with nothing registered every caller sees every name, a claim
/// authorizer gives exactly its claims, an API key carries the names it was issued with, disabled authorization
/// restricts nobody, and a failing authorizer fails the request instead of letting it through.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNameAuthorizerTests
{
	private const string CLAIM_TYPE = "workflow_names";

	// At least as long as the shortest key the handler looks up in a store.
	private const string DYNAMIC_KEY = "wfk_a-dynamic-key-of-the-key-store";

	private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

	[Fact]
	public async Task NoAuthorizer_AnyCaller_SeesEveryName()
	{
		IReadOnlyList<string> patterns = await ResolveAsync(Context(Principal())).ConfigureAwait(true);

		Assert.Equal(["*"], patterns);
	}

	[Fact]
	public async Task ClaimAuthorizer_CallerWithClaims_GetsEachClaimValueAsOnePattern()
	{
		ClaimsPrincipal caller = Principal(new Claim(CLAIM_TYPE, "Orders/*"), new Claim(CLAIM_TYPE, "Billing payments"));

		IReadOnlyList<string> patterns = await ResolveAsync(Context(caller, new ClaimWorkflowNameAuthorizer(CLAIM_TYPE))).ConfigureAwait(true);

		Assert.Equal(["Orders/*", "Billing payments"], patterns);
	}

	[Fact]
	public async Task ClaimAuthorizer_CallerWithoutTheClaim_SeesNothing()
	{
		IReadOnlyList<string> patterns = await ResolveAsync(Context(Principal(new Claim("scope", "x")), new ClaimWorkflowNameAuthorizer(CLAIM_TYPE))).ConfigureAwait(true);

		Assert.Empty(patterns);
	}

	[Fact]
	public async Task ClaimAuthorizer_ApiKeyCaller_GetsTheNamesOfItsKeyNotTheClaim()
	{
		ClaimsPrincipal caller = KeyPrincipal(["Orders"], new Claim(CLAIM_TYPE, "*"));

		IReadOnlyList<string> patterns = await new ClaimWorkflowNameAuthorizer(CLAIM_TYPE).GetNamePatternsAsync(caller, "default", Token).ConfigureAwait(true);

		Assert.Equal(["Orders"], patterns);
	}

	[Fact]
	public async Task HostAuthorizer_ApiKeyCaller_IsNotAskedAndGetsTheNamesOfItsKey()
	{
		RecordingAuthorizer authorizer = new(["*"]);

		IReadOnlyList<string> patterns = await ResolveAsync(Context(KeyPrincipal(["Orders"]), authorizer)).ConfigureAwait(true);

		Assert.Equal(["Orders"], patterns);
		Assert.Equal(0, authorizer.Calls);
	}

	// A bearer token is not an API key, whatever claims it carries: its own list of patterns must not count.
	[Fact]
	public async Task BearerCaller_CarryingTheApiKeyNameClaims_GetsTheAnswerOfTheHostAuthorizer()
	{
		ClaimsPrincipal caller = new(new ClaimsIdentity([.. WorkflowApiKeyClaims.Create(["*"])], "Bearer"));
		RecordingAuthorizer authorizer = new(["Orders"]);

		IReadOnlyList<string> patterns = await ResolveAsync(Context(caller, authorizer)).ConfigureAwait(true);

		Assert.Equal(["Orders"], patterns);
		Assert.Equal(1, authorizer.Calls);
	}

	[Fact]
	public async Task BearerCaller_CarryingTheApiKeyNameClaims_WithNoAuthorizerSeesEveryNameNotTheClaims()
	{
		ClaimsPrincipal caller = new(new ClaimsIdentity([.. WorkflowApiKeyClaims.Create(["Orders"])], "Bearer"));

		Assert.Equal(["*"], await ResolveAsync(Context(caller)).ConfigureAwait(true));
	}

	[Fact]
	public async Task ClaimAuthorizer_BearerCallerCarryingTheApiKeyNameClaims_GetsItsOwnClaimsOnly()
	{
		ClaimsPrincipal caller = new(new ClaimsIdentity([.. WorkflowApiKeyClaims.Create(["*"]), new Claim(CLAIM_TYPE, "Orders")], "Bearer"));

		IReadOnlyList<string> patterns = await new ClaimWorkflowNameAuthorizer(CLAIM_TYPE).GetNamePatternsAsync(caller, "default", Token).ConfigureAwait(true);

		Assert.Equal(["Orders"], patterns);
	}

	[Fact]
	public async Task ApiKeyCaller_KeyWithNoNames_SeesNothing()
	{
		IReadOnlyList<string> patterns = await ResolveAsync(Context(KeyPrincipal([]))).ConfigureAwait(true);

		Assert.Empty(patterns);
	}

	[Fact]
	public async Task HostAuthorizer_Caller_GetsItsAnswerAndTheTaskHubIsPassed()
	{
		RecordingAuthorizer authorizer = new(["Orders"]);

		IReadOnlyList<string> patterns = await ResolveAsync(Context(Principal(), authorizer), "ops").ConfigureAwait(true);

		Assert.Equal(["Orders"], patterns);
		Assert.Equal("ops", authorizer.LastTaskHub);
	}

	[Fact]
	public async Task HostAuthorizer_AskedTwiceInOneRequest_AnswersOnceFromTheFirstAnswer()
	{
		RecordingAuthorizer authorizer = new(["Orders"]);
		HttpContext context = Context(Principal(), authorizer);

		await ResolveAsync(context).ConfigureAwait(true);
		IReadOnlyList<string> second = await ResolveAsync(context).ConfigureAwait(true);

		Assert.Equal(["Orders"], second);
		Assert.Equal(1, authorizer.Calls);
	}

	[Fact]
	public async Task HostAuthorizer_ReturnsNull_SeesNothing()
	{
		IReadOnlyList<string> patterns = await ResolveAsync(Context(Principal(), new RecordingAuthorizer(null))).ConfigureAwait(true);

		Assert.Empty(patterns);
	}

	[Fact]
	public async Task HostAuthorizer_Throws_FailsTheRequest()
	{
		RecordingAuthorizer authorizer = new([]) { Failure = new InvalidOperationException("The directory is down.") };

		await Assert.ThrowsAsync<InvalidOperationException>(() => ResolveAsync(Context(Principal(), authorizer))).ConfigureAwait(true);
	}

	[Fact]
	public async Task AuthorizationDisabled_EveryCaller_IsUnrestricted()
	{
		RecordingAuthorizer authorizer = new([]);

		IReadOnlyList<string> patterns = await ResolveAsync(Context(Principal(), authorizer, authorizationDisabled: true)).ConfigureAwait(true);

		Assert.Equal(["*"], patterns);
		Assert.Equal(0, authorizer.Calls);
	}

	[Fact]
	public async Task StaticKey_WithoutNames_SeesEveryName()
	{
		ClaimsPrincipal caller = await AuthenticatedAsync(StaticKeyOptions(null), null, "static-key").ConfigureAwait(true);

		Assert.Equal(["*"], await ResolveAsync(Context(caller)).ConfigureAwait(true));
	}

	[Fact]
	public async Task StaticKey_WithNames_SeesOnlyThose()
	{
		ClaimsPrincipal caller = await AuthenticatedAsync(StaticKeyOptions(["Orders/*", "Billing"]), null, "static-key").ConfigureAwait(true);

		Assert.Equal(["Orders/*", "Billing"], await ResolveAsync(Context(caller)).ConfigureAwait(true));
	}

	[Fact]
	public async Task StaticKey_WithAnEmptyNameList_SeesNothing()
	{
		ClaimsPrincipal caller = await AuthenticatedAsync(StaticKeyOptions([]), null, "static-key").ConfigureAwait(true);

		Assert.Empty(await ResolveAsync(Context(caller)).ConfigureAwait(true));
	}

	[Fact]
	public async Task DatabaseKey_NamedStore_CarriesTheGrantedNamesAndScopes()
	{
		FakeNamedApiKeyStore store = new() { Grant = new ApiKeyGrant { Scopes = "workflow.workflows.read", WorkflowNames = ["Orders"] } };

		ClaimsPrincipal caller = await AuthenticatedAsync(new WorkflowApiOptions(), store, DYNAMIC_KEY).ConfigureAwait(true);

		Assert.Equal(["Orders"], await ResolveAsync(Context(caller)).ConfigureAwait(true));
		Assert.Equal("workflow.workflows.read", caller.FindFirst("scope")!.Value);
		Assert.Equal(1, store.GrantLookups);
		Assert.Equal(0, store.ScopeLookups);
	}

	[Fact]
	public async Task DatabaseKey_NamedStoreGrantWithNoNames_SeesNothing()
	{
		FakeNamedApiKeyStore store = new() { Grant = new ApiKeyGrant { Scopes = "workflow.workflows.read", WorkflowNames = [] } };

		ClaimsPrincipal caller = await AuthenticatedAsync(new WorkflowApiOptions(), store, DYNAMIC_KEY).ConfigureAwait(true);

		Assert.Empty(await ResolveAsync(Context(caller)).ConfigureAwait(true));
	}

	[Fact]
	public async Task DatabaseKey_StoreWithoutNames_SeesEveryName()
	{
		FakeApiKeyStore store = new() { ValidateScopesResult = "workflow.workflows.read" };

		ClaimsPrincipal caller = await AuthenticatedAsync(new WorkflowApiOptions(), store, DYNAMIC_KEY).ConfigureAwait(true);

		Assert.Equal(["*"], await ResolveAsync(Context(caller)).ConfigureAwait(true));
	}

	// The throttle check comes first and a miss is still counted, so the grant lookup must not skip RecordFailure.
	[Fact]
	public async Task DatabaseKey_NamedStoreMiss_IsCountedByTheFailureThrottle()
	{
		FakeNamedApiKeyStore store = new();
		ApiKeyFailureThrottle throttle = new(new ApiKeyFailureThrottleOptions { MaxFailuresPerAddress = 1 }, TimeProvider.System);
		WorkflowApiOptions options = new();

		AuthenticateResult first = await AuthenticateAsync(options, store, DYNAMIC_KEY, throttle).ConfigureAwait(true);
		AuthenticateResult second = await AuthenticateAsync(options, store, DYNAMIC_KEY, throttle).ConfigureAwait(true);

		Assert.False(first.Succeeded);
		Assert.False(second.Succeeded);
		Assert.Equal(1, store.GrantLookups);
	}

	[Fact]
	public void Security_StaticKeyWithABlankName_StopsTheHost()
	{
		WorkflowApiOptions options = StaticKeyOptions(["Orders", " "]);
		options.Authentication.Authority = "https://issuer.test";
		options.Authentication.Audience = "workflow-api-tests";

		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
			() => new ServiceCollection().AddWorkflowApiSecurity(options, new TestEnvironment()));

		Assert.Contains("WorkflowNames", failure.Message, StringComparison.Ordinal);
	}

	private static WorkflowApiOptions StaticKeyOptions(IReadOnlyList<string>? names)
	{
		WorkflowApiOptions options = new();
		options.Authentication.ApiKeys = [new WorkflowApiKeyOptions { Key = "static-key", Scopes = "workflow.workflows.read", WorkflowNames = names }];
		return options;
	}

	private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

	private static ClaimsPrincipal KeyPrincipal(string[] names, params Claim[] claims)
	{
		ClaimsIdentity identity = new([.. claims, .. WorkflowApiKeyClaims.Create(names)], WorkflowApiKeyClaims.AUTHENTICATION_TYPE);
		return new ClaimsPrincipal(identity);
	}

	private static DefaultHttpContext Context(ClaimsPrincipal user, IWorkflowNameAuthorizer? authorizer = null, bool authorizationDisabled = false)
	{
		WorkflowApiOptions options = new();
		options.Authentication.DisableAuthorization = authorizationDisabled;
		ServiceCollection services = new();
		services.AddSingleton(options);
		if (authorizer is not null)
		{
			services.AddSingleton(authorizer);
		}

		return new DefaultHttpContext { RequestServices = services.BuildServiceProvider(), User = user };
	}

	private static Task<IReadOnlyList<string>> ResolveAsync(HttpContext context, string taskHub = "default")
		=> WorkflowNameAccess.GetPatternsAsync(context, taskHub, Token);

	private static async Task<ClaimsPrincipal> AuthenticatedAsync(WorkflowApiOptions options, IWorkflowApiKeyStore? store, string key)
	{
		AuthenticateResult result = await AuthenticateAsync(options, store, key, new ApiKeyFailureThrottle(new ApiKeyFailureThrottleOptions(), TimeProvider.System)).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		return result.Principal!;
	}

	private static async Task<AuthenticateResult> AuthenticateAsync(WorkflowApiOptions options, IWorkflowApiKeyStore? store, string key, ApiKeyFailureThrottle throttle)
	{
		ServiceCollection services = new();
		services.AddOptions();
		using ServiceProvider provider = services.BuildServiceProvider();

		DefaultHttpContext context = new();
		context.Request.Headers["X-API-Key"] = key;
		context.Request.RouteValues["taskHub"] = "default";

		ApiKeyAuthenticationHandler handler = new(
			provider.GetRequiredService<IOptionsMonitor<AuthenticationSchemeOptions>>(),
			NullLoggerFactory.Instance,
			UrlEncoder.Default,
			options,
			throttle,
			store);
		await handler.InitializeAsync(new AuthenticationScheme("ApiKey", null, typeof(ApiKeyAuthenticationHandler)), context).ConfigureAwait(true);

		return await handler.AuthenticateAsync().ConfigureAwait(true);
	}

	private sealed class RecordingAuthorizer(IReadOnlyList<string>? answer) : IWorkflowNameAuthorizer
	{
		public Exception? Failure { get; init; }

		public int Calls { get; private set; }

		public string? LastTaskHub { get; private set; }

		public Task<IReadOnlyList<string>> GetNamePatternsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default)
		{
			Calls++;
			LastTaskHub = taskHub;
			return Failure is { } failure ? Task.FromException<IReadOnlyList<string>>(failure) : Task.FromResult(answer!);
		}
	}

	private sealed class TestEnvironment : IHostEnvironment
	{
		public string EnvironmentName { get; set; } = Environments.Production;

		public string ApplicationName { get; set; } = "tests";

		public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

		public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
	}
}
