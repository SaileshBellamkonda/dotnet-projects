// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the API's authorization surface: that endpoints are protected, that the development bypass works, and
/// that the bypass cannot leave Development.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowApiSecurityTests
{
	private static readonly string[] _noEntities = [];
	private static readonly string[] _reviewedEntity = ["@e@1"];

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnonymousCaller_IsChallenged_RatherThanServed()
	{
		// The load-bearing assertion of the whole security slice. Every other test here would pass against an API
		// that authenticated nobody, because they all reach the endpoint one way or another.
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DevelopmentBypass_ServesTheCallerWithoutAToken()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData("Production")]
	[InlineData("Staging")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DevelopmentBypass_OutsideDevelopment_FailsToStart(string environmentName)
	{
		// The failure this guards produces no error, no log line and no symptom: an API serving every endpoint
		// anonymously looks exactly like one serving them correctly, until someone notices the data is public. So
		// the bypass refuses to load rather than warning, and the refusal is asserted for more than one non-dev
		// environment name because "not Development" is the actual rule, not "is Production".
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings(), environmentName);

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() =>
			{
				using HttpClient client = factory.CreateClient();
				return Task.CompletedTask;
			}).ConfigureAwait(true);

		Assert.Contains("DisableAuthorization", failure.Message, StringComparison.Ordinal);
		Assert.Contains(environmentName, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AuthorizationEnabled_WithoutAnAuthority_FailsToStart()
	{
		// The opposite misconfiguration, and it fails loudly on its own: without an authority every token would be
		// rejected. Still caught at startup, because "every request 401s" is a slow way to learn it.
		using WorkflowApiFactory factory = new(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["WorkflowApi:TaskHubs:default:ConnectionString"] = WorkflowApiFactory.UNUSED_CONNECTION_STRING,
		});

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() =>
			{
				using HttpClient client = factory.CreateClient();
				return Task.CompletedTask;
			}).ConfigureAwait(true);

		Assert.Contains("Authority", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AuthorizationEnabled_WithoutAnAudience_FailsToStart()
	{
		// A blank audience does not reject tokens -- it turns audience validation OFF. The deployment works, and any
		// correctly-signed token from the same issuer is accepted, including one minted for a different application
		// that shares the identity provider. There is no symptom, which is why this has to fail at startup.
		using WorkflowApiFactory factory = new(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["WorkflowApi:Authentication:Authority"] = "https://localhost/unreachable-issuer",
			["WorkflowApi:TaskHubs:default:ConnectionString"] = WorkflowApiFactory.UNUSED_CONNECTION_STRING,
		});

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() =>
			{
				using HttpClient client = factory.CreateClient();
				return Task.CompletedTask;
			}).ConfigureAwait(true);

		Assert.Contains("Audience", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TaskHubWithoutAConnectionString_FailsToStart_NamingTheHub()
	{
		using WorkflowApiFactory factory = new(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["WorkflowApi:Authentication:DisableAuthorization"] = "true",
			["WorkflowApi:TaskHubs:orders:HubName"] = "orders",
		});

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() =>
			{
				using HttpClient client = factory.CreateClient();
				return Task.CompletedTask;
			}).ConfigureAwait(true);

		// Naming the hub is the point: a deployment with several hubs otherwise learns only that one of them is
		// wrong, which is the least useful half of the message.
		Assert.Contains("orders", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UnknownTaskHub_IsNotFound_RatherThanServedFromAnotherHub()
	{
		// Multi-tenancy's load-bearing negative. An unrecognized route segment resolving to *some* hub would be a
		// cross-tenant read, and it would look like a successful request.
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings("orders"));
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/not-a-hub", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TaskHubLookup_IsCaseConsistentAcrossTheEntrypointAndTheEndpoints()
	{
		// Reported by review as a live defect -- entrypoint reading an OrdinalIgnoreCase dictionary while every other
		// handler used ordinal keyed DI -- but it DOES NOT REPRODUCE, and the reason is worth keeping. The comparer on
		// WorkflowApiOptions.TaskHubs is a property initializer, and the configuration binder replaces the whole
		// dictionary rather than filling the one it finds, so the OrdinalIgnoreCase it was constructed with is
		// discarded and both paths were already ordinal. Corruption-checked: reverting the lookup fails nothing.
		//
		// Kept anyway, as a guard rather than a regression test. The two paths now use literally the same resolution,
		// and this fails if they ever diverge again -- including if someone "fixes" the comparer and reintroduces it.
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings("orders"));
		using HttpClient client = factory.CreateClient();
		CancellationToken ct = TestContext.Current.CancellationToken;

		using HttpResponseMessage entrypoint = await client.GetAsync(new Uri("/v1/api/ORDERS", UriKind.Relative), ct).ConfigureAwait(true);
		using HttpResponseMessage endpoint = await client.GetAsync(new Uri("/v1/api/ORDERS/workflows", UriKind.Relative), ct).ConfigureAwait(true);

		Assert.Equal(endpoint.StatusCode, entrypoint.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValidTokenWithTheRequiredScope_IsServed()
	{
		// Every test above this one proves a rejection path. None of them proves the positive: that a real,
		// correctly signed and scoped token actually gets through. WithLocalJwtSigningKey/JwtTestTokenFactory exist
		// so this can be proven rather than assumed - see both types' remarks for why nothing did this before.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.DISCOVERY_READ]);

		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValidTokenCarryingItsScopesOnlyAsScp_IsServed()
	{
		// Microsoft Entra ID names a delegated token's scope claim "scp", not "scope". The JWT handler's default inbound
		// claim mapping renames "scp" to a schemas.microsoft.com URI before authorization ever sees it, so this passes
		// only while that mapping is switched off -- with it on, the token authenticates and is answered 403.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.DISCOVERY_READ], scopeClaimType: "scp");

		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValidTokenWithoutTheRequiredScope_IsForbidden()
	{
		// The other half of the positive proof: a token that authenticates successfully but was not granted the
		// operation's scope must still be rejected. Without this, AValidTokenWithTheRequiredScope_IsServed alone
		// could not tell a real scope check from an authorization policy that accepts any authenticated caller.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, ["workflow.unrelated.scope"]);

		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_WithoutTheCleanScope_IsForbidden_BeforeItsBodyIsLookedAt()
	{
		// The route deletes entities. A caller that may only read them is refused as a caller, whatever the body says, so a
		// body with no ids never tells it more than a body with ids would.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.ENTITIES_READ]);
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1"] };

		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndLocalJwtSigningKey(store, signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage noIds = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _noEntities }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		using HttpResponseMessage withIds = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _reviewedEntity }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, noIds.StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, withIds.StatusCode);
		Assert.Equal(0, store.ApplyEntityCleanupCalls);
		Assert.Equal(["@e@1"], store.EmptyEntities);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_WithTheCleanScope_IsHeldToItsIds()
	{
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.ENTITIES_CLEAN]);
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1", "@e@2"] };

		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndLocalJwtSigningKey(store, signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage noIds = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _noEntities }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		using HttpResponseMessage withIds = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _reviewedEntity }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, noIds.StatusCode);
		Assert.Equal(HttpStatusCode.OK, withIds.StatusCode);
		Assert.Equal(1, store.ApplyEntityCleanupCalls);
		Assert.Equal(["@e@2"], store.EmptyEntities);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsWhatThisSpecificCallerIsAuthorizedFor_NotJustWhatTheDeploymentSupports()
	{
		// EntrypointResponse.Authorized must reflect the real caller, not a blanket "authenticated == everything".
		// Two scopes granted, out of nine defined, proves this is a genuine per-policy check rather than a single
		// authenticated-user assertion reported nine times.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(
			signingKey,
			Issuer,
			Audience,
			[WorkflowApiPolicies.DISCOVERY_READ, WorkflowApiPolicies.WORKFLOWS_CONTROL]);

		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		JsonElement authorized = await AuthorizedElementAsync(response).ConfigureAwait(true);

		Assert.True(authorized.GetProperty(WorkflowApiPolicies.DISCOVERY_READ).GetBoolean());
		Assert.True(authorized.GetProperty(WorkflowApiPolicies.WORKFLOWS_CONTROL).GetBoolean());
		Assert.False(authorized.GetProperty(WorkflowApiPolicies.WORKFLOWS_PURGE).GetBoolean());
		Assert.False(authorized.GetProperty(WorkflowApiPolicies.ENTITIES_CLEAN).GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_WithAuthorizationDisabled_ReportsEveryPolicyAuthorized()
	{
		// The None-mode counterpart: every policy is registered with RequireAssertion(_ => true) when
		// DisableAuthorization is set, so the entrypoint must report all nine as authorized, not zero and not a
		// stale default.
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		JsonElement authorized = await AuthorizedElementAsync(response).ConfigureAwait(true);

		Assert.All(WorkflowApiPolicies.All, policy => Assert.True(authorized.GetProperty(policy).GetBoolean()));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ForAJwtHoldingTheStoreScope_ReportsTheStorePolicyUnauthorized()
	{
		// The store policy is pinned to the API-key scheme, so no JWT passes it whatever it carries, and the discovery
		// document has to say so. The admin policy, pinned to JWT, is the control: the same token must still pass it.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(
			signingKey,
			Issuer,
			Audience,
			[WorkflowApiPolicies.DISCOVERY_READ, WorkflowApiPolicies.STORE, WorkflowApiPolicies.ADMIN]);

		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		JsonElement authorized = await AuthorizedElementAsync(response).ConfigureAwait(true);

		Assert.False(authorized.GetProperty(WorkflowApiPolicies.STORE).GetBoolean());
		Assert.True(authorized.GetProperty(WorkflowApiPolicies.ADMIN).GetBoolean());
		Assert.True(authorized.GetProperty(WorkflowApiPolicies.DISCOVERY_READ).GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ForAnApiKeyHoldingTheAdminScope_ReportsTheAdminPolicyUnauthorized()
	{
		// The inverse pin: the admin policy accepts a JWT only. The store policy is the control.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = "secret-key";
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] =
			$"{WorkflowApiPolicies.DISCOVERY_READ} {WorkflowApiPolicies.STORE} {WorkflowApiPolicies.ADMIN}";

		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		JsonElement authorized = await AuthorizedElementAsync(response).ConfigureAwait(true);

		Assert.False(authorized.GetProperty(WorkflowApiPolicies.ADMIN).GetBoolean());
		Assert.True(authorized.GetProperty(WorkflowApiPolicies.STORE).GetBoolean());
		Assert.True(authorized.GetProperty(WorkflowApiPolicies.DISCOVERY_READ).GetBoolean());
	}

	/// <summary>Reads the entrypoint response body and returns its <c>authorized</c> property.</summary>
	private static async Task<JsonElement> AuthorizedElementAsync(HttpResponseMessage response)
	{
		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		return document.RootElement.GetProperty("authorized").Clone();
	}

	private static Dictionary<string, string?> SecuredSettingsWithTwoHubs()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:TaskHubs:hub-b:ConnectionString"] = WorkflowApiFactory.UNUSED_CONNECTION_STRING;
		return settings;
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValidTokenWithAMatchingHubClaim_IsServed()
	{
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.DISCOVERY_READ], hubs: ["hub-b"]);

		using WorkflowApiFactory factory = new(SecuredSettingsWithTwoHubs());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/hub-b", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValidTokenWithANonMatchingHubClaim_IsForbidden()
	{
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.DISCOVERY_READ], hubs: ["hub-b"]);

		using WorkflowApiFactory factory = new(SecuredSettingsWithTwoHubs());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		// The scope is right; only the hub is wrong - proves this is HubRequirement denying, not ScopeRequirement.
		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Theory]
	[InlineData("not-a-hub")]
	[InlineData("default")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallerRestrictedToOneHub_IsToldTheSameForAnUnknownHubAndForAHubItMayNotUse(string taskHub)
	{
		// Authorization runs before the lookup that answers 404, so the API does not say which hubs exist: a hub that is
		// not configured and a configured one the caller may not use both answer 403.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.DISCOVERY_READ], hubs: ["hub-b"]);

		using WorkflowApiFactory factory = new(SecuredSettingsWithTwoHubs());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri($"/v1/api/{taskHub}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValidTokenWithNoHubClaim_StillAuthorizesEveryConfiguredHub()
	{
		// The backward-compat regression guard: a token minted before workflow_hub existed must keep working
		// against every hub, not just the one AValidTokenWithTheRequiredScope_IsServed happens to request.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.DISCOVERY_READ]);

		using WorkflowApiFactory factory = new(SecuredSettingsWithTwoHubs());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/hub-b", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ForAHubRestrictedCallerAtItsOwnHub_StillReportsTheOperationAuthorized()
	{
		// Exercises the entrypoint probe's own resource fix specifically. The outer request already proves this
		// caller may reach hub-b (framework-supplied AuthorizationMiddleware always resolves the real resource).
		// Without passing http as the resource to the inner per-policy probe too, HubRequirement can never
		// resolve this route's taskHub there and fails closed for every hub-restricted caller - reporting
		// DISCOVERY_READ as unauthorized even though this exact caller just used it to reach this endpoint.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.DISCOVERY_READ], hubs: ["hub-b"]);

		using WorkflowApiFactory factory = new(SecuredSettingsWithTwoHubs());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/hub-b", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		JsonElement authorized = await AuthorizedElementAsync(response).ConfigureAwait(true);

		Assert.True(authorized.GetProperty(WorkflowApiPolicies.DISCOVERY_READ).GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PolicyNames_AreUniqueAndNamespaced()
	{
		// The policy list is hand-maintained, and a duplicated constant would silently register one policy twice
		// while leaving the operation it was meant for sharing another's requirements.
		Assert.Equal(WorkflowApiPolicies.All.Count, WorkflowApiPolicies.All.Distinct(StringComparer.Ordinal).Count());
		Assert.All(WorkflowApiPolicies.All, policy => Assert.StartsWith("workflow.", policy, StringComparison.Ordinal));
	}
}
