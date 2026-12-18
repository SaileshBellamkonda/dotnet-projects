// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text.Encodings.Web;

using GoldBull.Workflow.Api.Configuration;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves <c>ApiKey</c> authentication end to end against a real secured host: a configured key really
/// authenticates and is subject to the same per-operation scope policy as a JWT, an unconfigured key is rejected,
/// and configuring at least one key never changes behavior for a caller still presenting a JWT.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ApiKeyAuthenticationTests
{
	// At least as long as the shortest key the handler looks up.
	private const string DYNAMIC_KEY = "wfk_a-dynamic-key-of-the-key-store";
	private const string UNREGISTERED_KEY = "wfk_a-key-nobody-ever-registered";

	private static Dictionary<string, string?> SecuredSettingsWithApiKey(string key, string scopes)
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = key;
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = scopes;
		return settings;
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AConfiguredKeyWithTheRequiredScope_IsServed()
	{
		using WorkflowApiFactory factory = new(SecuredSettingsWithApiKey("secret-key", WorkflowApiPolicies.DISCOVERY_READ));
		using HttpClient client = factory.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AConfiguredKeyWithoutTheRequiredScope_IsForbidden()
	{
		// Proves the claim shape ApiKeyAuthenticationHandler builds really is compatible with ScopeRequirement -
		// not a new authorization path, the exact same one a JWT goes through.
		using WorkflowApiFactory factory = new(SecuredSettingsWithApiKey("secret-key", "workflow.unrelated.scope"));
		using HttpClient client = factory.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWrongKey_IsUnauthorized()
	{
		using WorkflowApiFactory factory = new(SecuredSettingsWithApiKey("secret-key", WorkflowApiPolicies.DISCOVERY_READ));
		using HttpClient client = factory.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "not-the-configured-key");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NoApiKeysConfigured_AnXApiKeyHeader_IsIgnored_RatherThanAuthenticating()
	{
		// The regression guard: a deployment that never configures a key must still reject an X-API-Key caller.
		// The ApiKey scheme is registered unconditionally (the store plane's policy needs it to always resolve),
		// so this proves the handler itself fails an empty configured-key list rather than relying on the scheme
		// being absent - a caller cannot authenticate by guessing that the header exists either way.
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using HttpClient client = factory.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "anything");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithApiKeysConfigured_ABearerJwtCaller_StillWorksUnaffected()
	{
		// Proves the two schemes coexist rather than one displacing the other: configuring an API key must not
		// break the JWT Bearer path every other caller still uses.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.DISCOVERY_READ]);

		using WorkflowApiFactory factory = new(SecuredSettingsWithApiKey("secret-key", WorkflowApiPolicies.DISCOVERY_READ));
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADynamicallyRegisteredStore_AMatchingPresentedKey_Authenticates()
	{
		// No static keys configured at all - this proves the handler's fallback path, not the fast path above.
		FakeApiKeyStore apiKeyStore = new() { ValidateScopesResult = WorkflowApiPolicies.DISCOVERY_READ };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(apiKeyStore);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", DYNAMIC_KEY);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(("default", DYNAMIC_KEY), apiKeyStore.LastValidateRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADynamicallyRegisteredStore_ANonMatchingPresentedKey_IsUnauthorized()
	{
		FakeApiKeyStore apiKeyStore = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(apiKeyStore);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", UNREGISTERED_KEY);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	private static Dictionary<string, string?> SecuredSettingsWithTwoHubsAndARestrictedKey(string key, string scopes, string restrictedToHub)
	{
		Dictionary<string, string?> settings = SecuredSettingsWithApiKey(key, scopes);
		settings["WorkflowApi:TaskHubs:hub-b:ConnectionString"] = WorkflowApiFactory.UNUSED_CONNECTION_STRING;
		settings["WorkflowApi:Authentication:ApiKeys:0:HubNames:0"] = restrictedToHub;
		return settings;
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestrictedKey_AgainstAnUnnamedHub_IsUnauthorized()
	{
		// SecuredSettingsWithApiKey configures "default"; this key names only "hub-a". A fake dynamic store
		// proves the mismatch fails outright rather than falling through to it - the same fail-fast precedent
		// AConfiguredStaticKey_TakesPriorityOverTheDynamicStore_WithNoDynamicLookupPerformed already establishes.
		FakeApiKeyStore apiKeyStore = new() { ValidateScopesResult = WorkflowApiPolicies.DISCOVERY_READ };
		using WorkflowApiFactory factory = new(SecuredSettingsWithTwoHubsAndARestrictedKey("secret-key", WorkflowApiPolicies.DISCOVERY_READ, "hub-a"));
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(apiKeyStore);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		Assert.Null(apiKeyStore.LastValidateRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestrictedKey_AgainstItsNamedHub_IsServed()
	{
		Dictionary<string, string?> settings = SecuredSettingsWithTwoHubsAndARestrictedKey("secret-key", WorkflowApiPolicies.DISCOVERY_READ, "hub-b");
		using WorkflowApiFactory factory = new(settings);
		using HttpClient client = factory.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/hub-b", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnrestrictedKey_StillAuthorizesEveryConfiguredHub()
	{
		// The backward-compat regression guard: a key with no HubNames must keep authorizing every hub, not just
		// the one the pre-existing single-hub tests happen to request.
		Dictionary<string, string?> settings = SecuredSettingsWithApiKey("secret-key", WorkflowApiPolicies.DISCOVERY_READ);
		settings["WorkflowApi:TaskHubs:hub-b:ConnectionString"] = WorkflowApiFactory.UNUSED_CONNECTION_STRING;
		using WorkflowApiFactory factory = new(settings);
		using HttpClient client = factory.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/hub-b", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ABlankConfiguredKey_FailsToStart(string key)
	{
		using WorkflowApiFactory factory = new(SecuredSettingsWithApiKey(key, WorkflowApiPolicies.DISCOVERY_READ));

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() =>
			{
				using HttpClient client = factory.CreateClient();
				return Task.CompletedTask;
			}).ConfigureAwait(true);

		Assert.Contains("ApiKeys:0:Key", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AConfiguredKeyWithBlankScopes_FailsToStart()
	{
		using WorkflowApiFactory factory = new(SecuredSettingsWithApiKey("secret-key", " "));

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() =>
			{
				using HttpClient client = factory.CreateClient();
				return Task.CompletedTask;
			}).ConfigureAwait(true);

		Assert.Contains("ApiKeys:0:Scopes", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEmptyPresentedKey_IsIgnored_WithoutAnyDynamicLookup()
	{
		// Driven through the handler: a test client does not send an empty header, and the handler is where the key is read.
		FakeApiKeyStore apiKeyStore = new() { ValidateScopesResult = WorkflowApiPolicies.DISCOVERY_READ };
		WorkflowApiOptions apiOptions = new();
		using ServiceProvider services = new ServiceCollection().AddLogging().AddOptions().BuildServiceProvider();
		ApiKeyAuthenticationHandler handler = new(
			services.GetRequiredService<IOptionsMonitor<AuthenticationSchemeOptions>>(),
			services.GetRequiredService<ILoggerFactory>(),
			UrlEncoder.Default,
			apiOptions,
			new ApiKeyFailureThrottle(new ApiKeyFailureThrottleOptions(), TimeProvider.System),
			apiKeyStore);
		DefaultHttpContext context = new();
		context.Request.Headers["X-API-Key"] = string.Empty;
		context.Request.RouteValues["taskHub"] = "default";
		await handler.InitializeAsync(new AuthenticationScheme("ApiKey", null, typeof(ApiKeyAuthenticationHandler)), context).ConfigureAwait(true);

		AuthenticateResult result = await handler.AuthenticateAsync().ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Null(apiKeyStore.LastValidateRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestrictedKey_PresentedWhereTheRouteNamesNoHub_CarriesItsHubsAsHubClaims()
	{
		// The hub list names no task hub, so the key's own list is never compared there; the claim is what a hub-aware check
		// (HubRequirement, the hub list's filter) can still read. Driven through the handler itself because no HTTP route
		// exposes the principal of a key.
		WorkflowApiOptions apiOptions = new();
		apiOptions.Authentication.ApiKeys = [new WorkflowApiKeyOptions { Key = "secret-key", Scopes = WorkflowApiPolicies.DISCOVERY_READ, HubNames = ["hub-a", "hub-b"] }];
		using ServiceProvider services = new ServiceCollection().AddLogging().AddOptions().BuildServiceProvider();
		ApiKeyAuthenticationHandler handler = new(
			services.GetRequiredService<IOptionsMonitor<AuthenticationSchemeOptions>>(),
			services.GetRequiredService<ILoggerFactory>(),
			UrlEncoder.Default,
			apiOptions,
			new ApiKeyFailureThrottle(new ApiKeyFailureThrottleOptions(), TimeProvider.System));
		DefaultHttpContext context = new();
		context.Request.Headers["X-API-Key"] = "secret-key";
		await handler.InitializeAsync(new AuthenticationScheme("ApiKey", null, typeof(ApiKeyAuthenticationHandler)), context).ConfigureAwait(true);

		AuthenticateResult result = await handler.AuthenticateAsync().ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Equal(["hub-a", "hub-b"], result.Principal!.FindAll(HubRequirement.CLAIM_TYPE).Select(claim => claim.Value).Order(StringComparer.Ordinal));
		Assert.True(HubRequirement.IsSatisfiedBy(result.Principal, "hub-a"));
		Assert.False(HubRequirement.IsSatisfiedBy(result.Principal, "hub-c"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AConfiguredStaticKey_TakesPriorityOverTheDynamicStore_WithNoDynamicLookupPerformed()
	{
		FakeApiKeyStore apiKeyStore = new() { ValidateScopesResult = WorkflowApiPolicies.DISCOVERY_READ };
		using WorkflowApiFactory factory = new(SecuredSettingsWithApiKey("secret-key", WorkflowApiPolicies.DISCOVERY_READ));
		using WebApplicationFactory<Program> host = factory.WithApiKeyStore(apiKeyStore);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		// The static check is a fast, no-I/O path; a caller it already satisfies should never reach the store.
		Assert.Null(apiKeyStore.LastValidateRequest);
	}
}
