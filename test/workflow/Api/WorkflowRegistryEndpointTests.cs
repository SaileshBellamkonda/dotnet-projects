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

using DefinitionResponse = GoldBull.Workflow.Api.Client.DefinitionResponse;
using WorkerResponse = GoldBull.Workflow.Api.Client.WorkerResponse;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the worker and definition reads: what is merged from the healthy workers, what a hub without a registry
/// answers, what discovery reports, and who may call each.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowRegistryEndpointTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";

	private static readonly DateTime _older = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	private static readonly DateTime _newer = new(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Workers_ListsEveryWorker_TheStaleOnesIncluded()
	{
		FakeWorkerRegistryWorkflowStore store = new()
		{
			Workers =
			[
				FakeWorkerRegistryWorkflowStore.Worker("a", definitions: [Published("Order", "V1")]),
				FakeWorkerRegistryWorkflowStore.Worker("b", isStale: true),
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<IReadOnlyList<WorkerResponse>> response = await api.ListWorkersAsync("default", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(["a", "b"], response.Content!.Select(static worker => worker.WorkerId));
		Assert.Equal([false, true], response.Content!.Select(static worker => worker.IsStale));
		Assert.Equal(TimeSpan.FromSeconds(30), response.Content![0].HeartbeatInterval);
		Assert.Equal("Workflow", Assert.Single(response.Content[0].Definitions).Kind);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Definitions_MergeTheHealthyWorkers_WithTheNewestSchema()
	{
		FakeWorkerRegistryWorkflowStore store = new()
		{
			Workers =
			[
				FakeWorkerRegistryWorkflowStore.Worker("old", registeredAt: _older, definitions:
				[
					Published("Order", "V1", """{"type":"string"}"""),
					new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Entity, Name = "Counter" },
				]),
				FakeWorkerRegistryWorkflowStore.Worker("new", registeredAt: _newer, definitions: [Published("Order", "V1", """{"type":"object"}""")]),
				FakeWorkerRegistryWorkflowStore.Worker("silent", isStale: true, registeredAt: _newer, definitions: [Published("Gone", "V1")]),
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<IReadOnlyList<DefinitionResponse>> response = await api.ListDefinitionsAsync("default", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(["Workflow Order", "Entity Counter"], response.Content!.Select(static definition => $"{definition.Kind} {definition.Name}"));
		DefinitionResponse order = response.Content![0];
		Assert.Equal("V1", order.Version);
		Assert.Equal(2, order.WorkerCount);
		Assert.Equal("object", order.InputSchema!.Value.GetProperty("type").GetString());
		Assert.Null(response.Content[1].Version);
		Assert.Null(response.Content[1].InputSchema);
		Assert.Equal(1, response.Content[1].WorkerCount);
	}

	// The same step of two workers is one entry, told as the worker that registered last tells it. A stale worker counts
	// for nothing.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Definitions_WithSteps_AddTheStepsOfTheHealthyWorkers_AfterTheDefinitions()
	{
		FakeWorkerRegistryWorkflowStore store = StoreWithSteps();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<IReadOnlyList<DefinitionResponse>> response = await api.ListDefinitionsWithStepsAsync("default", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(
			["Workflow Order V1", "Step Mail/Send V1", "Step Orders/Ship V1", "Step Orders/Ship V2"],
			response.Content!.Select(static definition => $"{definition.Kind} {definition.Name} {definition.Version}"));

		DefinitionResponse ship = response.Content![2];
		Assert.Equal(2, ship.WorkerCount);
		Assert.Equal("Ship", ship.Label);
		Assert.Equal("Ships an order.", ship.Description);
		Assert.Equal("object", ship.InputSchema!.Value.GetProperty("type").GetString());
		Assert.Equal("boolean", ship.OutputSchema!.Value.GetProperty("type").GetString());

		DefinitionResponse mail = response.Content[1];
		Assert.Null(mail.Label);
		Assert.Null(mail.InputSchema);
		Assert.Null(mail.OutputSchema);
		Assert.Equal(1, mail.WorkerCount);
	}

	// The list of a caller that does not ask holds what it held before steps were published. A workflow entry does say
	// what its worker publishes about it.
	[Theory]
	[InlineData("/v1/api/default/definitions")]
	[InlineData("/v1/api/default/definitions?includeSteps=false")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Definitions_WithoutSteps_ListNone(string path)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(StoreWithSteps());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		JsonElement order = Assert.Single(document.RootElement.EnumerateArray());
		Assert.Equal("Order", order.GetProperty("name").GetString());
		Assert.Equal("Orders", order.GetProperty("label").GetString());
		Assert.Equal("Places an order.", order.GetProperty("description").GetString());
		Assert.Equal("string", order.GetProperty("outputSchema").GetProperty("type").GetString());
	}

	[Theory]
	[InlineData("/v1/api/default/workers", false)]
	[InlineData("/v1/api/default/workers", true)]
	[InlineData("/v1/api/default/definitions", false)]
	[InlineData("/v1/api/default/definitions", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Reads_OfAHubThatKeepsNoRegistry_Are501(string path, bool declaresTheFacet)
	{
		// A store without the facet, and a proxy that has it but fronts one without.
		FakeWorkflowStore store = declaresTheFacet ? new FakeWorkerRegistryWorkflowStore { Workers = null } : new FakeWorkflowStore();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsWhetherARegistryIsKept(bool declaresTheFacet)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(declaresTheFacet ? new FakeWorkerRegistryWorkflowStore() : new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		JsonElement features = document.RootElement.GetProperty("features");
		Assert.Equal(declaresTheFacet, features.GetProperty(WorkflowApiFeatures.WORKER_LIST).GetBoolean());
		Assert.Equal(declaresTheFacet, features.GetProperty(WorkflowApiFeatures.DEFINITION_LIST).GetBoolean());

		// The client's copies are what a UI looks the flags up by.
		Assert.Equal(WorkflowApiFeatures.WORKER_LIST, WorkflowApiFeatureNames.WORKER_LIST);
		Assert.Equal(WorkflowApiFeatures.DEFINITION_LIST, WorkflowApiFeatureNames.DEFINITION_LIST);
	}

	[Theory]
	[InlineData("/v1/api/default/workers", WorkflowApiPolicies.WORKFLOWS_READ, HttpStatusCode.Forbidden)]
	[InlineData("/v1/api/default/workers", WorkflowApiPolicies.WORKERS_READ, HttpStatusCode.OK)]
	[InlineData("/v1/api/default/definitions", WorkflowApiPolicies.WORKERS_READ, HttpStatusCode.Forbidden)]
	[InlineData("/v1/api/default/definitions", WorkflowApiPolicies.WORKFLOWS_CREATE, HttpStatusCode.OK)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Reads_NeedTheirOwnScopes(string path, string scope, HttpStatusCode expected)
	{
		FakeWorkerRegistryWorkflowStore store = new();
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(
			signingKey,
			ISSUER,
			AUDIENCE,
			services => services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store));
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
			"Bearer",
			JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [scope]));

		using HttpResponseMessage response = await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	private static FakeWorkerRegistryWorkflowStore StoreWithSteps()
	{
		WorkflowDefinitionDescriptor order = new()
		{
			Kind = WorkflowDefinitionKind.Workflow,
			Name = "Order",
			Version = "V1",
			Label = "Orders",
			Description = "Places an order.",
			OutputSchema = """{"type":"string"}""",
		};
		WorkflowStepDescriptor ship = new()
		{
			Name = "Orders/Ship",
			Version = "V1",
			Label = "Ship",
			Description = "Ships an order.",
			InputSchema = """{"type":"object"}""",
			OutputSchema = """{"type":"boolean"}""",
		};

		return new FakeWorkerRegistryWorkflowStore
		{
			Workers =
			[
				FakeWorkerRegistryWorkflowStore.Worker("old", registeredAt: _older, definitions: [order]) with
				{
					Steps = [ship with { Label = "Old", InputSchema = null }],
				},
				FakeWorkerRegistryWorkflowStore.Worker("new", registeredAt: _newer, definitions: [order]) with
				{
					Steps = [ship with { Version = "V2" }, ship, new WorkflowStepDescriptor { Name = "Mail/Send", Version = "V1" }],
				},
				FakeWorkerRegistryWorkflowStore.Worker("silent", isStale: true, registeredAt: _newer) with
				{
					Steps = [new WorkflowStepDescriptor { Name = "Gone", Version = "V1" }],
				},
			],
		};
	}

	private static WorkflowDefinitionDescriptor Published(string name, string version, string? inputSchema = null)
		=> new() { Kind = WorkflowDefinitionKind.Workflow, Name = name, Version = version, InputSchema = inputSchema };
}
