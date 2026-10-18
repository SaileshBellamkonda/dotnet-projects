// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the store plane's worker registry routes: what reaches the store, what a worker's untrusted words are refused
/// for, and what a store without a registry answers.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowWorkerStoreEndpointTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Register_ReachesTheStore_WithItsDefinitions()
	{
		FakeWorkerRegistryWorkflowStore store = new();

		HttpStatusCode status = await PostAsync(store, "register", Registration("worker-1")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, status);
		Assert.Equal("worker-1", store.LastRegistration!.WorkerId);
		Assert.Equal(TimeSpan.FromSeconds(30), store.LastRegistration.HeartbeatInterval);
		WorkflowDefinitionDescriptor definition = Assert.Single(store.LastRegistration.Definitions);
		Assert.Equal(WorkflowDefinitionKind.Workflow, definition.Kind);
		Assert.Equal("""{"type":"object"}""", definition.InputSchema);
	}

	[Theory]
	[InlineData(false, "worker-1", null)]
	[InlineData(true, "", null)]
	[InlineData(true, "worker\n1", null)]
	[InlineData(true, "worker-1", "not json")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Register_ForAStoreWithoutARegistryOrBeyondTheLimits_IsRefused(bool declaresTheFacet, string workerId, string? inputSchema)
	{
		FakeWorkflowStore store = declaresTheFacet ? new FakeWorkerRegistryWorkflowStore() : new FakeWorkflowStore();

		HttpStatusCode status = await PostAsync(store, "register", Registration(workerId, inputSchema ?? """{"type":"object"}""")).ConfigureAwait(true);

		Assert.Equal(declaresTheFacet ? HttpStatusCode.BadRequest : HttpStatusCode.NotImplemented, status);
		Assert.Null((store as FakeWorkerRegistryWorkflowStore)?.LastRegistration);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Heartbeat_SaysWhetherTheWorkerIsRegistered()
	{
		FakeWorkerRegistryWorkflowStore store = new() { Workers = [FakeWorkerRegistryWorkflowStore.Worker("worker-1")] };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		foreach ((string workerId, bool expected) in new[] { ("worker-1", true), ("worker-2", false) })
		{
			using HttpResponseMessage response = await http.PostAsJsonAsync(
				new Uri("/v1/api/default/store/workers/heartbeat", UriKind.Relative),
				new WorkerIdRequest { WorkerId = workerId },
				TestContext.Current.CancellationToken).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
			WorkerHeartbeatResponse? body = await response.Content.ReadFromJsonAsync<WorkerHeartbeatResponse>(TestContext.Current.CancellationToken).ConfigureAwait(true);
			Assert.Equal(expected, body!.Known);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Remove_ReachesTheStore()
	{
		FakeWorkerRegistryWorkflowStore store = new();

		HttpStatusCode status = await PostAsync(store, "remove", new WorkerIdRequest { WorkerId = "worker-1" }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, status);
		Assert.Equal("worker-1", store.LastRemovedWorkerId);
	}

	[Theory]
	[InlineData(false, HttpStatusCode.NotImplemented)]
	[InlineData(true, HttpStatusCode.NotImplemented)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task List_OfAStoreThatKeepsNoRegistry_Is501(bool declaresTheFacet, HttpStatusCode expected)
	{
		// A store without the facet, and a proxy that has it but fronts one without.
		FakeWorkflowStore store = declaresTheFacet ? new FakeWorkerRegistryWorkflowStore { Workers = null } : new FakeWorkflowStore();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http
			.GetAsync(new Uri("/v1/api/default/store/workers", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	private static WorkflowWorkerRegistration Registration(string workerId, string inputSchema = """{"type":"object"}""") => new()
	{
		WorkerId = workerId,
		HeartbeatInterval = TimeSpan.FromSeconds(30),
		Definitions = [new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Order", Version = "V1", InputSchema = inputSchema }],
	};

	/// <summary>Posts to one registry route of a host that maps the store plane.</summary>
	private static async Task<HttpStatusCode> PostAsync<T>(FakeWorkflowStore store, string route, T body)
	{
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/store/workers/{route}", UriKind.Relative), body, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return response.StatusCode;
	}

	private static Dictionary<string, string?> StoreEnabledSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		return settings;
	}
}
