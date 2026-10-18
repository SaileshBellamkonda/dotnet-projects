// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the hub list: which hubs each caller is told about, who may ask at all, and that no hub can take its route.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowHubListTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListHubs_ReturnsEveryConfiguredHubByName()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.WithTaskHubs(WorkflowApiFactory.UnsecuredSettings("orders"), "billing"));
		using HttpClient http = factory.CreateClient();
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);

		ApiResponse<HubListResponse> response = await client.ListHubsAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(["billing", "orders"], response.Content!.Hubs.Select(hub => hub.Name));
	}

	[Theory]
	[InlineData(null, "default,hub-b")]
	[InlineData("hub-b elsewhere", "hub-b")]
	[InlineData("elsewhere", "")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListHubs_TellsAJwtOnlyAboutTheHubsItsClaimNames(string? hubClaim, string expected)
	{
		using HttpResponseMessage response = await ListWithTokenAsync([WorkflowApiPolicies.HUBS_LIST], hubClaim?.Split(' ')).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		TaskHubListResponse? body = await response.Content.ReadFromJsonAsync<TaskHubListResponse>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(expected, string.Join(',', body!.Hubs.Select(hub => hub.Name)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListHubs_WithoutTheScope_IsForbidden()
	{
		using HttpResponseMessage response = await ListWithTokenAsync([WorkflowApiPolicies.DISCOVERY_READ], hubs: null).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListHubs_RejectsAnApiKey_EvenCarryingTheScope()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = "secret-key";
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = WorkflowApiPolicies.HUBS_LIST;
		using WorkflowApiFactory factory = new(settings);
		using HttpClient client = factory.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/hubs", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	// The two refusals again, one layer up: through the Refit client that the screens use, over the same secured host. The
	// access check of the screens branches on exactly these statuses.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheClient_AnswersForbidden_ForATokenWithoutTheScope()
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.DISCOVERY_READ], hubs: null);
		using WorkflowApiFactory factory = new(WorkflowApiFactory.WithTaskHubs(WorkflowApiFactory.SecuredSettings(), "hub-b"));
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);

		using ApiResponse<HubListResponse> response = await client.ListHubsAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheClient_AnswersUnauthorized_ForAnApiKeyCarryingTheScope()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = "secret-key";
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = WorkflowApiPolicies.HUBS_LIST;
		using WorkflowApiFactory factory = new(settings);
		using HttpClient http = factory.CreateClient();
		http.DefaultRequestHeaders.Add("X-API-Key", "secret-key");
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);

		using ApiResponse<HubListResponse> response = await client.ListHubsAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsTheHubList()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.True(document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.HUB_LIST).GetBoolean());
	}

	[Theory]
	[InlineData("hubs")]
	[InlineData("Hubs")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ATaskHubNamedLikeTheHubListRoute_FailsToStart(string taskHub)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings(taskHub));

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() =>
			{
				using HttpClient client = factory.CreateClient();
				return Task.CompletedTask;
			}).ConfigureAwait(true);

		Assert.Contains($"TaskHubs:{taskHub}", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>Asks a secured host serving <c>default</c> and <c>hub-b</c> for its hub list with a signed token.</summary>
	private static async Task<HttpResponseMessage> ListWithTokenAsync(string[] scopes, string[]? hubs)
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, scopes, hubs);

		using WorkflowApiFactory factory = new(WorkflowApiFactory.WithTaskHubs(WorkflowApiFactory.SecuredSettings(), "hub-b"));
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		return await client.GetAsync(new Uri("/v1/api/hubs", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}
}
