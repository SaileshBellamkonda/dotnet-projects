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
/// Proves the limit and fairness routes: they are there only when a host maps them, each needs its policy, a caller
/// restricted to some workflow names gets none of them, and each refusal has its own status.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Underscores improve readability in test method names, and UPPER_SNAKE_CASE is this repository's constant style.")]
public sealed class WorkflowLimitEndpointTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";
	private const string LIMIT = """{"name":"mail","maxConcurrent":3}""";
	private const string SETTINGS = """{"enabled":true,"defaultWeight":2}""";
	private const string KEY = """{"key":"tenant-a","weight":3}""";

	/// <summary>Every limit and fairness route, with a body where it takes one and the store member it has to reach.</summary>
	public static TheoryData<string, string, string?, string> Routes { get; } = new()
	{
		{ "GET", "limits", null, nameof(IWorkflowLimitStore.ListLimitsAsync) },
		{ "GET", "limits/mail", null, nameof(IWorkflowLimitStore.GetLimitUsageAsync) },
		{ "PUT", "limits/mail", LIMIT, nameof(IWorkflowLimitStore.SetLimitAsync) },
		{ "DELETE", "limits/mail", null, nameof(IWorkflowLimitStore.DeleteLimitAsync) },
		{ "GET", "fairness", null, nameof(IWorkflowLimitStore.GetFairnessSettingsAsync) },
		{ "PUT", "fairness", SETTINGS, nameof(IWorkflowLimitStore.SetFairnessSettingsAsync) },
		{ "PUT", "fairness/keys/tenant-a", KEY, nameof(IWorkflowLimitStore.SetFairnessKeyAsync) },
		{ "DELETE", "fairness/keys/tenant-a", null, nameof(IWorkflowLimitStore.DeleteFairnessKeyAsync) },
		{ "GET", "fairness/usage", null, nameof(IWorkflowLimitStore.GetFairnessUsageAsync) },
	};

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task EveryRoute_WhenNotMapped_Is404_AndReachesNoStore(string method, string route, string? body, string member)
	{
		FakeLimitWorkflowStore store = FakeLimitWorkflowStore.Seeded();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.DoesNotContain(member, store.Calls);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task EveryRoute_WhenMapped_ReachesTheStore(string method, string route, string? body, string member)
	{
		FakeLimitWorkflowStore store = FakeLimitWorkflowStore.Seeded();
		using WorkflowApiFactory factory = new(LimitSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, $"{method} {route} answered {(int)response.StatusCode}.");
		Assert.Contains(member, store.Calls);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task EveryRoute_OnAStoreThatEnforcesNoLimits_Is501_AndOnAnUnknownHubIs404(string method, string route, string? body, string member)
	{
		Assert.NotEmpty(member);
		using WorkflowApiFactory factory = new(LimitSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage unsupported = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);
		using HttpResponseMessage unknown = await SendAsync(http, method, $"unknown-hub/{route}", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, unsupported.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task EveryRoute_WithItsPolicy_IsServed(string method, string route, string? body, string member)
	{
		(HttpStatusCode status, FakeLimitWorkflowStore store) = await SendSecuredAsync(method, route, body, [PolicyFor(method)]).ConfigureAwait(true);

		Assert.InRange((int)status, 200, 299);
		Assert.Contains(member, store.Calls);
	}

	// The other limit policy is the near miss: reading does not let a caller change anything, nor the other way round.
	[Theory]
	[MemberData(nameof(Routes))]
	public async Task EveryRoute_WithoutItsPolicy_Is403_AndReachesNoStore(string method, string route, string? body, string member)
	{
		string other = PolicyFor(method) == WorkflowApiPolicies.LIMITS_READ ? WorkflowApiPolicies.LIMITS_MANAGE : WorkflowApiPolicies.LIMITS_READ;

		(HttpStatusCode status, FakeLimitWorkflowStore store) = await SendSecuredAsync(method, route, body, [other]).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, status);
		Assert.DoesNotContain(member, store.Calls);
	}

	// The data covers the whole hub and names tenants, so holding both policies is not enough for such a caller.
	[Theory]
	[MemberData(nameof(Routes))]
	public async Task EveryRoute_ForACallerRestrictedToSomeNames_Is403_AndReachesNoStore(string method, string route, string? body, string member)
	{
		(HttpStatusCode status, FakeLimitWorkflowStore store) = await SendSecuredAsync(
			method, route, body, [WorkflowApiPolicies.LIMITS_READ, WorkflowApiPolicies.LIMITS_MANAGE], new FakeWorkflowNameAuthorizer("Order*")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, status);
		Assert.DoesNotContain(member, store.Calls);
	}

	// Each record states its own bounds; a body that breaks one, or names another limit or key than the route, is refused.
	[Theory]
	[InlineData("limits/mail", """{"name":"other","maxConcurrent":3}""")]
	[InlineData("limits/mail", """{"name":"mail","maxConcurrent":-1}""")]
	[InlineData("limits/mail", """{"name":"mail","ratePermits":1}""")]
	[InlineData("limits/mail", "{}")]
	[InlineData("fairness", """{"defaultWeight":0}""")]
	[InlineData("fairness/keys/tenant-a", """{"key":"tenant-b","weight":3}""")]
	[InlineData("fairness/keys/tenant-a", """{"key":"tenant-a","weight":1001}""")]
	public async Task Put_ABodyTheRecordRefuses_Is400_AndChangesNothing(string route, string body)
	{
		FakeLimitWorkflowStore store = FakeLimitWorkflowStore.Seeded();
		using WorkflowApiFactory factory = new(LimitSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "PUT", $"default/{route}", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(store.Calls);
	}

	[Theory]
	[InlineData("GET", "limits/none")]
	[InlineData("DELETE", "limits/none")]
	[InlineData("DELETE", "fairness/keys/none")]
	public async Task AnUnknownLimitOrKey_Is404(string method, string route)
	{
		using WorkflowApiFactory factory = new(LimitSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(FakeLimitWorkflowStore.Seeded());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Theory]
	[InlineData(true, true, true)]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	public async Task Entrypoint_ReportsLimits_OnlyWhenMappedAndKept(bool mapped, bool kept, bool expected)
	{
		using WorkflowApiFactory factory = new(mapped ? LimitSettings() : WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(kept ? new FakeLimitWorkflowStore() : new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "GET", "default").ConfigureAwait(true);
		using JsonDocument entrypoint = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.Equal(expected, entrypoint.RootElement.GetProperty("features").GetProperty(Contracts.WorkflowApiFeatures.LIMITS).GetBoolean());
	}

	[Theory]
	[InlineData("*", true)]
	[InlineData("Order*", false)]
	public async Task Entrypoint_ReportsTheLimitPolicies_AsRefusedToARestrictedCaller(string pattern, bool expected)
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(
			signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.DISCOVERY_READ, WorkflowApiPolicies.LIMITS_READ, WorkflowApiPolicies.LIMITS_MANAGE]);
		using WorkflowApiFactory factory = new(LimitSettings(WorkflowApiFactory.SecuredSettings()));
		using WebApplicationFactory<Program> host = SecuredHost(factory, signingKey, new FakeLimitWorkflowStore(), new FakeWorkflowNameAuthorizer(pattern));
		using HttpClient http = Bearer(host, token);

		using HttpResponseMessage response = await SendAsync(http, "GET", "default").ConfigureAwait(true);
		using JsonDocument entrypoint = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		JsonElement authorized = entrypoint.RootElement.GetProperty("authorized");
		Assert.Equal(expected, authorized.GetProperty(WorkflowApiPolicies.LIMITS_READ).GetBoolean());
		Assert.Equal(expected, authorized.GetProperty(WorkflowApiPolicies.LIMITS_MANAGE).GetBoolean());
	}

	[Fact]
	public void TheFeatureAndPolicyNames_AreTheOnesTheClientPublishes()
	{
		Assert.Equal(Contracts.WorkflowApiFeatures.LIMITS, WorkflowApiFeatureNames.LIMITS);
		Assert.Equal(WorkflowApiPolicies.LIMITS_READ, WorkflowApiPolicyNames.LIMITS_READ);
		Assert.Equal(WorkflowApiPolicies.LIMITS_MANAGE, WorkflowApiPolicyNames.LIMITS_MANAGE);
	}

	private static string PolicyFor(string method) => method == "GET" ? WorkflowApiPolicies.LIMITS_READ : WorkflowApiPolicies.LIMITS_MANAGE;

	private static Dictionary<string, string?> LimitSettings(Dictionary<string, string?>? settings = null)
	{
		settings ??= WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableLimits"] = "true";
		return settings;
	}

	private static async Task<(HttpStatusCode Status, FakeLimitWorkflowStore Store)> SendSecuredAsync(
		string method, string route, string? body, IReadOnlyList<string> scopes, FakeWorkflowNameAuthorizer? authorizer = null)
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, scopes);
		FakeLimitWorkflowStore store = FakeLimitWorkflowStore.Seeded();
		using WorkflowApiFactory factory = new(LimitSettings(WorkflowApiFactory.SecuredSettings()));
		using WebApplicationFactory<Program> host = SecuredHost(factory, signingKey, store, authorizer);
		using HttpClient http = Bearer(host, token);

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);

		return (response.StatusCode, store);
	}

	private static WebApplicationFactory<Program> SecuredHost(WorkflowApiFactory factory, SecurityKey signingKey, FakeWorkflowStore store, FakeWorkflowNameAuthorizer? authorizer)
		=> factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			if (authorizer is not null)
			{
				services.AddSingleton<IWorkflowNameAuthorizer>(authorizer);
			}
		});

	private static HttpClient Bearer(WebApplicationFactory<Program> host, string token)
	{
		HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		return http;
	}

	private static async Task<HttpResponseMessage> SendAsync(HttpClient http, string method, string route, string? body = null)
	{
		using HttpRequestMessage request = new(new HttpMethod(method), new Uri($"/v1/api/{route}", UriKind.Relative));
		if (body is not null)
		{
			request.Content = new StringContent(body, Encoding.UTF8, "application/json");
		}

		return await http.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}
}
