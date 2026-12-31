// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the store plane's connector routes: what a worker reads, what a store without connectors answers, who is
/// refused, and that nothing on the plane writes a connector.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowConnectorStoreEndpointTests
{
	private const string LIST = "/v1/api/default/store/connectors";

	private const string GET = "/v1/api/default/store/connectors/crm/versions/2";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task List_GivesTheVersionsOfTheHub_WithoutDocuments()
	{
		using HttpResponseMessage response = await SendAsync(new FakeConnectorWorkflowStore(), LIST).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument json = JsonDocument.Parse(body);
		JsonElement version = Assert.Single(json.RootElement.EnumerateArray().ToArray());
		Assert.Equal("crm", version.GetProperty("name").GetString());
		Assert.Equal("Retired", version.GetProperty("status").GetString());
		Assert.False(version.TryGetProperty("document", out JsonElement document) && document.ValueKind != JsonValueKind.Null);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Get_GivesTheVersion_AndTheDocumentUnlessTheCallerHasIt(bool callerHasIt)
	{
		FakeConnectorWorkflowStore store = new();
		string? known = callerHasIt ? FakeConnectorWorkflowStore.Version.Sha256 : null;

		using HttpResponseMessage response = await SendAsync(store, known is null ? GET : $"{GET}?knownSha256={known}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(("crm", 2, known), store.LastRead);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument json = JsonDocument.Parse(body);
		Assert.Equal(!callerHasIt, json.RootElement.TryGetProperty("document", out JsonElement document) && document.ValueKind == JsonValueKind.String);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Get_OfAnUnknownVersion_Is404_AndSaysItIsTheConnector()
	{
		using HttpResponseMessage response = await SendAsync(new FakeConnectorWorkflowStore(), "/v1/api/default/store/connectors/crm/versions/3").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument json = JsonDocument.Parse(body);
		Assert.Equal("urn:goldbull:workflow:connector-not-found", json.RootElement.GetProperty("type").GetString());
	}

	[Theory]
	[InlineData(LIST, false)]
	[InlineData(GET, false)]
	// A store that says it cannot serve connectors, such as one refused access: final for a worker, so not a plain 500.
	[InlineData(LIST, true)]
	[InlineData(GET, true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStoreThatCannotServeConnectors_Is501(string route, bool declaresTheFacet)
	{
		FakeWorkflowStore store = declaresTheFacet
			? new FakeConnectorWorkflowStore { Failure = new WorkflowStoreConfigurationException("permission denied") }
			: new FakeWorkflowStore();

		using HttpResponseMessage response = await SendAsync(store, route).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Theory]
	[InlineData(LIST)]
	[InlineData(GET)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHostWithoutTheStorePlane_HasNoConnectorRoute(string route)
	{
		FakeConnectorWorkflowStore store = new();
		WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		await using ConfiguredAsyncDisposable factoryRelease = factory.ConfigureAwait(true);
		WebApplicationFactory<Program> host = factory.WithStore(store);
		await using ConfiguredAsyncDisposable hostRelease = host.ConfigureAwait(true);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri(route, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Null(store.LastRead);
	}

	// A key restricted to some workflow names is refused by the whole store plane, so it reads no connector at all.
	[Theory]
	[InlineData(LIST, "workflow.store", "*", HttpStatusCode.OK)]
	[InlineData(GET, "workflow.store", "*", HttpStatusCode.OK)]
	[InlineData(LIST, "workflow.store", "RestPublished/crm/*", HttpStatusCode.Forbidden)]
	[InlineData(GET, "workflow.store", "RestPublished/crm/*", HttpStatusCode.Forbidden)]
	[InlineData(LIST, "workflow.workflows.read", "*", HttpStatusCode.Forbidden)]
	[InlineData(GET, "workflow.workflows.read", "*", HttpStatusCode.Forbidden)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Reads_NeedTheStorePolicy_AndAKeyForEveryName(string route, string scope, string names, HttpStatusCode expected)
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = "secret-key";
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = scope;
		settings["WorkflowApi:Authentication:ApiKeys:0:HubNames:0"] = "default";
		settings["WorkflowApi:Authentication:ApiKeys:0:WorkflowNames:0"] = names;
		WorkflowApiFactory factory = new(settings);
		await using ConfiguredAsyncDisposable factoryRelease = factory.ConfigureAwait(true);
		FakeConnectorWorkflowStore store = new();
		WebApplicationFactory<Program> host = factory.WithStore(store);
		await using ConfiguredAsyncDisposable hostRelease = host.ConfigureAwait(true);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage response = await http.GetAsync(new Uri(route, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Equal(expected == HttpStatusCode.OK && route == GET, store.LastRead is not null);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheStorePlane_HasTheTwoConnectorReads_AndNothingThatWrites()
	{
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeConnectorWorkflowStore());
		using HttpClient http = host.CreateClient();

		string[] routes =
		[
			.. host.Services.GetRequiredService<EndpointDataSource>().Endpoints
				.OfType<RouteEndpoint>()
				.Where(static endpoint => endpoint.RoutePattern.RawText!.Contains("/store/", StringComparison.Ordinal)
					&& endpoint.RoutePattern.RawText.Contains("connector", StringComparison.OrdinalIgnoreCase))
				.Select(static endpoint => $"{string.Join(',', endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods)} {endpoint.RoutePattern.RawText}")
				.Order(StringComparer.Ordinal),
		];

		Assert.Equal(
			["GET /v1/api/{taskHub}/store/connectors", "GET /v1/api/{taskHub}/store/connectors/{name}/versions/{version:int}"],
			routes);
	}

	private static async Task<HttpResponseMessage> SendAsync(FakeWorkflowStore store, string route)
	{
		WorkflowApiFactory factory = new(StoreEnabledSettings());
		await using ConfiguredAsyncDisposable factoryRelease = factory.ConfigureAwait(true);
		WebApplicationFactory<Program> host = factory.WithStore(store);
		await using ConfiguredAsyncDisposable hostRelease = host.ConfigureAwait(true);
		using HttpClient http = host.CreateClient();

		return await http.GetAsync(new Uri(route, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static Dictionary<string, string?> StoreEnabledSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		return settings;
	}
}
