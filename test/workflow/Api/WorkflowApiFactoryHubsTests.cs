// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves that the factory can host an API with several task hubs, each with its own fakes, on a real socket, and what a
/// token that holds a hub claim sees of them.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowApiFactoryHubsTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";

	[Fact]
	public void WithTaskHubs_AddsOneConnectionStringEntryPerHub_AndReturnsTheSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();

		Dictionary<string, string?> returned = WorkflowApiFactory.WithTaskHubs(settings, "other", "third");

		Assert.Same(settings, returned);
		Assert.Equal(WorkflowApiFactory.UNUSED_CONNECTION_STRING, settings["WorkflowApi:TaskHubs:other:ConnectionString"]);
		Assert.Equal(WorkflowApiFactory.UNUSED_CONNECTION_STRING, settings["WorkflowApi:TaskHubs:third:ConnectionString"]);
		Assert.Contains("WorkflowApi:TaskHubs:default:ConnectionString", settings.Keys);
	}

	[Fact]
	public async Task AnUnsecuredApiWithTwoHubs_ListsBoth_AndEachHubAnswersFromItsOwnStore()
	{
		FakeWorkflowStore defaultStore = new() { SnapshotsById = new Dictionary<string, WorkflowSnapshot>(StringComparer.Ordinal) { ["only-in-default"] = Snapshot("only-in-default", "Default order") } };
		FakeWorkflowStore otherStore = new() { SnapshotsById = new Dictionary<string, WorkflowSnapshot>(StringComparer.Ordinal) { ["only-in-other"] = Snapshot("only-in-other", "Other order") } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.WithTaskHubs(WorkflowApiFactory.UnsecuredSettings(), "other"));
		Uri address = factory.StartOnRealKestrelServer(defaultStore, new FakeWorkflowClient(), extraHubs: [new WorkflowApiExtraHub("other", otherStore, new FakeWorkflowClient())]);
		using HttpClient http = new() { BaseAddress = address };
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);

		ApiResponse<HubListResponse> hubs = await client.ListHubsAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiResponse<WorkflowInstanceResponse> inDefault = await client.GetWorkflowAsync("default", "only-in-default", TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiResponse<WorkflowInstanceResponse> inOther = await client.GetWorkflowAsync("other", "only-in-other", TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Each hub knows only its own instance.
		ApiResponse<WorkflowInstanceResponse> crossed = await client.GetWorkflowAsync("other", "only-in-default", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(hubs.IsSuccessStatusCode, (hubs.Error as ApiException)?.Content);
		Assert.Equal(["default", "other"], hubs.Content!.Hubs.Select(static hub => hub.Name));
		Assert.Equal("Default order", inDefault.Content!.Name);
		Assert.Equal("Other order", inOther.Content!.Name);
		Assert.Equal(HttpStatusCode.NotFound, crossed.StatusCode);
	}

	[Fact]
	public async Task AnExtraHubsClient_IsTheOneItsHubStartsWith()
	{
		FakeWorkflowClient defaultClient = new();
		FakeWorkflowClient otherClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.WithTaskHubs(WorkflowApiFactory.UnsecuredSettings(), "other"));
		Uri address = factory.StartOnRealKestrelServer(new FakeWorkflowStore(), defaultClient, extraHubs: [new WorkflowApiExtraHub("other", new FakeWorkflowStore(), otherClient)]);
		using HttpClient http = new() { BaseAddress = address };
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);

		using ApiResponse<StartWorkflowResponse> started = await client
			.StartWorkflowAsync("other", new StartWorkflowRequest { Name = "Order", InstanceId = "o-1" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
		Assert.NotEmpty(otherClient.Calls);
		Assert.Empty(defaultClient.Calls);
	}

	[Fact]
	public async Task ASecuredApi_WithATokenHoldingTheHubClaimOther_ListsOnlyOther_AndForbidsTheDefaultHub()
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.HUBS_LIST, WorkflowApiPolicies.DISCOVERY_READ], hubs: ["other"]);
		using WorkflowApiFactory factory = new(WorkflowApiFactory.WithTaskHubs(WorkflowApiFactory.SecuredSettings(), "other"));
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);

		ApiResponse<HubListResponse> hubs = await client.ListHubsAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage forbidden = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage allowed = await http.GetAsync(new Uri("/v1/api/other", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["other"], hubs.Content!.Hubs.Select(static hub => hub.Name));
		Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
		Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
	}

	[Fact]
	public async Task ATokenFromTheIdentityProvider_KeepsItsHubClaimThroughARefresh_AndTheApiHonoursIt()
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		LocalTestIdentityProvider identityProvider = new() { AccessTokenClaims = [new("workflow_hub", "other")] };
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri authority = identityProvider.StartOnRealKestrelServer(signingKey, ISSUER, AUDIENCE);
			using HttpClient idp = new() { BaseAddress = authority };
			string refreshToken = await SignInForRefreshTokenAsync(idp).ConfigureAwait(true);
			string refreshed = await RefreshAsync(idp, refreshToken).ConfigureAwait(true);

			using WorkflowApiFactory factory = new(WorkflowApiFactory.WithTaskHubs(WorkflowApiFactory.SecuredSettings(), "other"));
			using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE);
			using HttpClient http = host.CreateClient();
			http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);

			// The refreshed token reaches only hub other. Without its claim it would reach every hub, and the 403 would be a 200.
			using HttpResponseMessage forbidden = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
			using HttpResponseMessage allowed = await http.GetAsync(new Uri("/v1/api/other", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
			Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
		}
	}

	private static async Task<string> SignInForRefreshTokenAsync(HttpClient idp)
	{
		const string RedirectUri = "http://localhost/signin-oidc";
		using HttpClientHandler handler = new() { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
		using HttpClient noRedirect = new(handler) { BaseAddress = idp.BaseAddress };
		using HttpResponseMessage authorize = await noRedirect
			.GetAsync(
				new Uri($"/connect/authorize?client_id=c&redirect_uri={Uri.EscapeDataString(RedirectUri)}&response_type=code&scope=openid%20offline_access%20{WorkflowApiPolicies.HUBS_LIST}%20{WorkflowApiPolicies.DISCOVERY_READ}&state=s&nonce=n", UriKind.Relative),
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		string code = authorize.Headers.Location!.Query.TrimStart('?').Split('&').Select(static pair => pair.Split('=', 2)).First(static pair => pair[0] == "code")[1];

		using FormUrlEncodedContent form = new(new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["grant_type"] = "authorization_code",
			["code"] = code,
			["client_id"] = "c",
			["redirect_uri"] = RedirectUri,
		});
		using HttpResponseMessage response = await idp.PostAsync(new Uri("/connect/token", UriKind.Relative), form, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		return body.RootElement.GetProperty("refresh_token").GetString()!;
	}

	private static async Task<string> RefreshAsync(HttpClient idp, string refreshToken)
	{
		using FormUrlEncodedContent form = new(new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["grant_type"] = "refresh_token",
			["refresh_token"] = refreshToken,
			["client_id"] = "c",
		});
		using HttpResponseMessage response = await idp.PostAsync(new Uri("/connect/token", UriKind.Relative), form, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		return body.RootElement.GetProperty("access_token").GetString()!;
	}

	private static WorkflowSnapshot Snapshot(string instanceId, string name) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" },
		Name = name,
		Status = WorkflowStatus.Running,
		CreatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
		LastUpdatedTime = new DateTime(2026, 1, 2, 3, 4, 6, DateTimeKind.Utc),
	};
}
