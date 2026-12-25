// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that the definition and worker lists name only the workflows and entities a restricted caller may see.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: every name-bearing list is cut, including the definitions
/// inside each worker, and what is counted from them (the workers behind a definition) is counted from the cut lists.
/// A worker whose definitions are all cut stays listed with none, since a worker is a host and not a name. There is no
/// read of one definition by name, so the lists are the whole of the registry's reads.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNameRegistryTests
{
	private static WorkflowDefinitionDescriptor Workflow(string name, string? version = null)
		=> new() { Kind = WorkflowDefinitionKind.Workflow, Name = name, Version = version, InputSchema = """{"type":"object","title":"input of NAME"}""".Replace("NAME", name, StringComparison.Ordinal) };

	private static WorkflowDefinitionDescriptor Entity(string name)
		=> new() { Kind = WorkflowDefinitionKind.Entity, Name = name };

	private static FakeWorkerRegistryWorkflowStore Store()
		=> new()
		{
			Workers =
			[
				FakeWorkerRegistryWorkflowStore.Worker("w-1", definitions: [Workflow("Orders"), Workflow("Secret"), Entity("Counter"), Entity("Vault"), Workflow(WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME, WorkflowConstants.WORKFLOW_ENTITY_CALL_VERSION)]),
				FakeWorkerRegistryWorkflowStore.Worker("w-2", definitions: [Workflow("Orders"), Workflow("Secret")]),
				FakeWorkerRegistryWorkflowStore.Worker("w-3", definitions: [Workflow("Secret")]),
			],
		};

	private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response)
	{
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	// Step names are cut by the same patterns, a service key prefix being part of the name.
	[Fact]
	public async Task RestrictedCaller_Steps_ShowOnlyAllowedNames_AndCountOnlyTheirWorkers()
	{
		FakeWorkerRegistryWorkflowStore store = new()
		{
			Workers =
			[
				FakeWorkerRegistryWorkflowStore.Worker("w-1") with { Steps = [Step("Orders"), Step("Secret"), Step("tenant/Orders")] },
				FakeWorkerRegistryWorkflowStore.Worker("w-2") with { Steps = [Step("Orders"), Step("Secret")] },
			],
		};
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"));

		using HttpResponseMessage response = await host.GetAsync("default/definitions?includeSteps=true", WorkflowApiPolicies.WORKFLOWS_CREATE).ConfigureAwait(true);
		using JsonDocument body = await ReadAsync(response).ConfigureAwait(true);

		Assert.Equal(
			[("Step", "Orders", 2)],
			body.RootElement.EnumerateArray()
				.Select(static item => (item.GetProperty("kind").GetString()!, item.GetProperty("name").GetString()!, item.GetProperty("workerCount").GetInt32())));
		Assert.DoesNotContain("Secret", body.RootElement.GetRawText(), StringComparison.Ordinal);
		Assert.DoesNotContain("tenant/", body.RootElement.GetRawText(), StringComparison.Ordinal);
	}

	private static WorkflowStepDescriptor Step(string name) => new() { Name = name, Version = "V1" };

	[Fact]
	public async Task RestrictedCaller_Definitions_ShowOnlyAllowedNames_AndCountOnlyTheirWorkers()
	{
		using WorkflowNameTestHost host = new(Store(), new FakeWorkflowNameAuthorizer("Orders", "Counter"));

		using HttpResponseMessage response = await host.GetAsync("default/definitions", WorkflowApiPolicies.WORKFLOWS_CREATE).ConfigureAwait(true);
		using JsonDocument body = await ReadAsync(response).ConfigureAwait(true);

		List<(string Kind, string Name, int Workers)> listed = [.. body.RootElement.EnumerateArray()
			.Select(static item => (item.GetProperty("kind").GetString()!, item.GetProperty("name").GetString()!, item.GetProperty("workerCount").GetInt32()))];
		Assert.Equal([("Workflow", "Orders", 2), ("Entity", "Counter", 1)], listed.OrderBy(static item => item.Kind == "Entity" ? 1 : 0));
		string text = body.RootElement.GetRawText();
		Assert.DoesNotContain("Secret", text, StringComparison.Ordinal);
		Assert.DoesNotContain("Vault", text, StringComparison.Ordinal);
		Assert.DoesNotContain("EntityCall", text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RestrictedCaller_Workers_ShowOnlyAllowedDefinitions_AndKeepAWorkerWithNone()
	{
		using WorkflowNameTestHost host = new(Store(), new FakeWorkflowNameAuthorizer("Orders", "Counter"));

		using HttpResponseMessage response = await host.GetAsync("default/workers", WorkflowApiPolicies.WORKERS_READ).ConfigureAwait(true);
		using JsonDocument body = await ReadAsync(response).ConfigureAwait(true);

		Dictionary<string, string[]> workers = body.RootElement.EnumerateArray().ToDictionary(
			static worker => worker.GetProperty("workerId").GetString()!,
			static worker => worker.GetProperty("definitions").EnumerateArray().Select(static definition => definition.GetProperty("name").GetString()!).Order(StringComparer.Ordinal).ToArray(),
			StringComparer.Ordinal);
		Assert.Equal(["w-1", "w-2", "w-3"], workers.Keys.Order(StringComparer.Ordinal));
		Assert.Equal(["Counter", "Orders"], workers["w-1"]);
		Assert.Equal(["Orders"], workers["w-2"]);
		Assert.Empty(workers["w-3"]);
		string text = body.RootElement.GetRawText();
		Assert.DoesNotContain("Secret", text, StringComparison.Ordinal);
		Assert.DoesNotContain("Vault", text, StringComparison.Ordinal);
		Assert.DoesNotContain("EntityCall", text, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RestrictedCaller_WithAnEmptyList_SeesNoDefinitionAndNoWorkerName()
	{
		using WorkflowNameTestHost host = new(Store(), new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage definitions = await host.GetAsync("default/definitions", WorkflowApiPolicies.WORKFLOWS_CREATE).ConfigureAwait(true);
		using HttpResponseMessage workers = await host.GetAsync("default/workers", WorkflowApiPolicies.WORKERS_READ).ConfigureAwait(true);
		using JsonDocument definitionsBody = await ReadAsync(definitions).ConfigureAwait(true);
		using JsonDocument workersBody = await ReadAsync(workers).ConfigureAwait(true);

		Assert.Equal(0, definitionsBody.RootElement.GetArrayLength());
		Assert.All(workersBody.RootElement.EnumerateArray(), static worker => Assert.Equal(0, worker.GetProperty("definitions").GetArrayLength()));
	}

	[Fact]
	public async Task RestrictedCaller_PatternsWork_AsOnEveryOtherRoute()
	{
		using WorkflowNameTestHost host = new(Store(), new FakeWorkflowNameAuthorizer("Ord?rs", "Coun*"));

		using HttpResponseMessage response = await host.GetAsync("default/definitions", WorkflowApiPolicies.WORKFLOWS_CREATE).ConfigureAwait(true);
		using JsonDocument body = await ReadAsync(response).ConfigureAwait(true);

		Assert.Equal(["Counter", "Orders"], body.RootElement.EnumerateArray().Select(static item => item.GetProperty("name").GetString()!).Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData("*")]
	[InlineData("Orders", "*")]
	public async Task UnrestrictedCaller_IsServedAsBefore(params string[] patterns)
	{
		using WorkflowNameTestHost host = new(Store(), new FakeWorkflowNameAuthorizer(patterns));

		using HttpResponseMessage definitions = await host.GetAsync("default/definitions", WorkflowApiPolicies.WORKFLOWS_CREATE).ConfigureAwait(true);
		using HttpResponseMessage workers = await host.GetAsync("default/workers", WorkflowApiPolicies.WORKERS_READ).ConfigureAwait(true);
		using JsonDocument definitionsBody = await ReadAsync(definitions).ConfigureAwait(true);
		using JsonDocument workersBody = await ReadAsync(workers).ConfigureAwait(true);

		// Secret, Vault, Orders and Counter; the built-in entity call workflow stays out of the definitions as it always did.
		Assert.Equal(4, definitionsBody.RootElement.GetArrayLength());
		Assert.Equal(3, workersBody.RootElement.GetArrayLength());
		Assert.Equal(5, workersBody.RootElement[0].GetProperty("definitions").GetArrayLength());
		Assert.Equal(3, definitionsBody.RootElement.EnumerateArray().Single(static item => item.GetProperty("name").GetString() == "Secret").GetProperty("workerCount").GetInt32());
	}
}
