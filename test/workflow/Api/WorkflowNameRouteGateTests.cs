// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Security.Claims;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that a caller restricted to some workflow names cannot reach a route that has not said how it handles names.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: an unrestricted caller sees no change, a restricted one is
/// refused with 403 on every route that is not declared (the store and admin planes always are), and only discovery, the
/// hub list and the OpenAPI document, which hold no instance data, stay open to it. The rest are declared as their
/// handlers learn to apply the names.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNameRouteGateTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";
	private const string NAME_CLAIM = "workflow_names";
	private const string STATIC_KEY = "static-key-for-the-name-gate-tests";

	[Fact]
	public void EveryRoute_IsGatedOrDeclared()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		settings["WorkflowApi:EnableAdmin"] = "true";
		settings["WorkflowApi:EnableApprovals"] = "true";
		using WorkflowApiFactory factory = new(settings);

		List<RouteEndpoint> endpoints = [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
			.OfType<RouteEndpoint>()
			.Where(static endpoint => endpoint.RoutePattern.RawText?.TrimStart('/').StartsWith("v1/api", StringComparison.Ordinal) == true
				|| endpoint.RoutePattern.RawText?.Contains("openapi", StringComparison.OrdinalIgnoreCase) == true)];

		// Routes of each plane, so that a filter that matched nothing could not make the assertion pass.
		Assert.Contains(endpoints, static endpoint => endpoint.RoutePattern.RawText!.Contains("/store/", StringComparison.Ordinal));
		Assert.Contains(endpoints, static endpoint => endpoint.RoutePattern.RawText!.Contains("/admin/", StringComparison.Ordinal));
		Assert.Contains(endpoints, static endpoint => endpoint.RoutePattern.RawText!.Contains("/approvals", StringComparison.Ordinal));
		Assert.Contains(endpoints, static endpoint => endpoint.RoutePattern.RawText!.Contains("openapi", StringComparison.OrdinalIgnoreCase));

		List<string> open = [.. endpoints
			.Where(static endpoint => endpoint.Metadata.GetMetadata<WorkflowNameGateMarker>() is null && endpoint.Metadata.GetMetadata<WorkflowNameTreatmentMetadata>() is null)
			.Select(static endpoint => $"{endpoint.DisplayName} [{endpoint.RoutePattern.RawText}]")];

		Assert.True(open.Count == 0, $"Routes with neither the name gate nor a name treatment:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", open)}");
	}

	[Fact]
	public void DiscoveryHubListAndOpenApi_AreDeclaredAsHoldingNoInstanceData()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		IReadOnlyList<RouteEndpoint> endpoints = [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];

		RouteEndpoint discovery = Assert.Single(endpoints, static endpoint => Named(endpoint, "Entrypoint"));
		RouteEndpoint hubs = Assert.Single(endpoints, static endpoint => Named(endpoint, "ListHubs"));
		RouteEndpoint openApi = Assert.Single(endpoints, static endpoint => endpoint.RoutePattern.RawText?.Contains("openapi", StringComparison.OrdinalIgnoreCase) == true);

		foreach (RouteEndpoint endpoint in new[] { discovery, hubs, openApi })
		{
			Assert.Equal(WorkflowNameTreatment.NoInstanceData, endpoint.Metadata.GetMetadata<WorkflowNameTreatmentMetadata>()?.Treatment);
		}
	}

	[Fact]
	public async Task RestrictedBearerCaller_UndeclaredRoutes_Are403_AndTheDeclaredOnesStayOpen()
	{
		using WorkflowApiFactory factory = new(SecuredSettings());
		using WebApplicationFactory<Program> host = SecuredHost(factory, withClaimAuthorizer: true, out SecurityKey signingKey);

		Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(host, signingKey, "default/workflows", WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true));
		Assert.Equal(HttpStatusCode.Forbidden, await GetAsync(host, signingKey, "default/admin/keys", WorkflowApiPolicies.ADMIN).ConfigureAwait(true));
		// Declared since its handler applies the names: the fake keeps no approvals, so it is the store that answers, not the gate.
		Assert.Equal(HttpStatusCode.NotImplemented, await GetAsync(host, signingKey, "default/approvals", WorkflowApiPolicies.APPROVALS_READ).ConfigureAwait(true));
		Assert.Equal(HttpStatusCode.OK, await GetAsync(host, signingKey, "default", WorkflowApiPolicies.DISCOVERY_READ).ConfigureAwait(true));
		Assert.Equal(HttpStatusCode.OK, await GetAsync(host, signingKey, "hubs", WorkflowApiPolicies.HUBS_LIST).ConfigureAwait(true));
	}

	[Fact]
	public async Task UnrestrictedBearerCaller_IsServedAsBefore()
	{
		using WorkflowApiFactory factory = new(SecuredSettings());
		using WebApplicationFactory<Program> host = SecuredHost(factory, withClaimAuthorizer: true, out SecurityKey signingKey);

		Assert.Equal(HttpStatusCode.OK, await GetAsync(host, signingKey, "default/workflows", WorkflowApiPolicies.WORKFLOWS_LIST, "*").ConfigureAwait(true));
		Assert.NotEqual(HttpStatusCode.Forbidden, await GetAsync(host, signingKey, "default/admin/keys", WorkflowApiPolicies.ADMIN, "*").ConfigureAwait(true));
	}

	[Fact]
	public async Task NoAuthorizerRegistered_EveryCaller_IsServedAsBefore()
	{
		using WorkflowApiFactory factory = new(SecuredSettings());
		using WebApplicationFactory<Program> host = SecuredHost(factory, withClaimAuthorizer: false, out SecurityKey signingKey);

		Assert.Equal(HttpStatusCode.OK, await GetAsync(host, signingKey, "default/workflows", WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true));
	}

	[Fact]
	public async Task RestrictedApiKey_StorePlane_Is403_WhileAnUnrestrictedKeyIsNot()
	{
		foreach ((string[]? names, bool refused) in new (string[]?, bool)[] { (["Orders"], true), ([], true), (null, false) })
		{
			Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
			settings["WorkflowApi:EnableStore"] = "true";
			settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = STATIC_KEY;
			settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = WorkflowApiPolicies.STORE;
			for (int index = 0; index < (names?.Length ?? 0); index++)
			{
				settings[$"WorkflowApi:Authentication:ApiKeys:0:WorkflowNames:{index}"] = names![index];
			}

			using WorkflowApiFactory factory = new(settings);
			using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
			using HttpClient client = host.CreateClient();
			client.DefaultRequestHeaders.Add("X-API-Key", STATIC_KEY);

			using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default/store/state/some-instance", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

			// An empty list cannot be configured, only set in code, so that case reads as an unset key here.
			if (names is { Length: 0 })
			{
				Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
				continue;
			}

			Assert.Equal(refused, response.StatusCode == HttpStatusCode.Forbidden);
		}
	}

	[Fact]
	public async Task AuthorizationDisabled_RestrictedAuthorizer_DoesNotRefuseAnyRoute()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), new FakeWorkflowClient());
		using WebApplicationFactory<Program> restricted = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddWorkflowNameClaimAuthorizer(NAME_CLAIM)));
		using HttpClient client = restricted.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default/workflows", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	private static bool Named(RouteEndpoint endpoint, string name)
		=> string.Equals(endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName, name, StringComparison.Ordinal);

	private static Dictionary<string, string?> SecuredSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:EnableAdmin"] = "true";
		settings["WorkflowApi:EnableApprovals"] = "true";
		return settings;
	}

	private static WebApplicationFactory<Program> SecuredHost(WorkflowApiFactory factory, bool withClaimAuthorizer, out SecurityKey signingKey)
	{
		signingKey = JwtTestTokenFactory.CreateSigningKey();
		FakeWorkflowStore store = new();

		return factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			if (withClaimAuthorizer)
			{
				services.AddWorkflowNameClaimAuthorizer(NAME_CLAIM);
			}
		});
	}

	/// <summary>Sends a GET as a bearer token holding one scope and, when given, one name pattern claim.</summary>
	private static async Task<HttpStatusCode> GetAsync(WebApplicationFactory<Program> host, SecurityKey signingKey, string route, string scope, string? pattern = null)
	{
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [scope], claims: pattern is null ? null : [new Claim(NAME_CLAIM, pattern)]);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.GetAsync(new Uri($"/v1/api/{route}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		return response.StatusCode;
	}
}
