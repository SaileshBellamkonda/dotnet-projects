// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

public sealed partial class WorkflowApiSecurityTests
{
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
}
