// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises <see cref="IWorkflowWorkerRegistry"/>: a worker listed with what it registered, replaced by a later
/// registration, kept fresh by heartbeats, listed as stale once silent, and forgotten when removed. Skipped for a store
/// without the facet.
/// </summary>
public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>A registered worker is listed with every definition it registered, and is not stale.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkersAsync_AfterRegistering_ReturnsTheWorkerAndItsDefinitions()
	{
		IWorkflowWorkerRegistry registry = RequireWorkerRegistry();
		WorkflowDefinitionDescriptor workflow = new() { Kind = WorkflowDefinitionKind.Workflow, Name = "Order", Version = "V1", InputSchema = """{"type":"object"}""" };
		WorkflowDefinitionDescriptor entity = new() { Kind = WorkflowDefinitionKind.Entity, Name = "Counter" };

		await registry.RegisterWorkerAsync(Registration("worker-b", [workflow, entity]), TestContext.Current.CancellationToken).ConfigureAwait(false);
		await registry.RegisterWorkerAsync(Registration("worker-a", []), TestContext.Current.CancellationToken).ConfigureAwait(false);

		IReadOnlyList<WorkflowWorkerInfo> workers = await ListWorkersAsync(registry).ConfigureAwait(false);

		Assert.Equal(["worker-a", "worker-b"], workers.Select(worker => worker.WorkerId));
		Assert.All(workers, worker => Assert.False(worker.IsStale));
		Assert.Empty(workers[0].Definitions);
		Assert.Equal(TimeSpan.FromMinutes(1), workers[1].HeartbeatInterval);
		Assert.Equal([workflow, entity], workers[1].Definitions);
	}

	/// <summary>Registering an id again replaces what was kept under it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RegisterWorkerAsync_Again_ReplacesTheWorker()
	{
		IWorkflowWorkerRegistry registry = RequireWorkerRegistry();
		await registry.RegisterWorkerAsync(Registration("worker", [Definition("Old")]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		await registry.RegisterWorkerAsync(
			Registration("worker", [Definition("New")]) with { HeartbeatInterval = TimeSpan.FromSeconds(45) },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowWorkerInfo worker = Assert.Single(await ListWorkersAsync(registry).ConfigureAwait(false));
		Assert.Equal(TimeSpan.FromSeconds(45), worker.HeartbeatInterval);
		Assert.Equal("New", Assert.Single(worker.Definitions).Name);
		Assert.True(worker.RegisteredAt <= worker.LastHeartbeatAt);
	}

	/// <summary>A heartbeat finds a registered worker and nothing else, and never registers one.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task HeartbeatWorkerAsync_SaysWhetherTheWorkerIsRegistered()
	{
		IWorkflowWorkerRegistry registry = RequireWorkerRegistry();

		Assert.False(await registry.HeartbeatWorkerAsync("nobody", TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Empty(await ListWorkersAsync(registry).ConfigureAwait(false));

		await registry.RegisterWorkerAsync(Registration("worker", []), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.True(await registry.HeartbeatWorkerAsync("worker", TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>A worker silent for more than three of its intervals is listed as stale, until it is heard from again.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkersAsync_MarksASilentWorkerStale_UntilItsNextHeartbeat()
	{
		IWorkflowWorkerRegistry registry = RequireWorkerRegistry();
		TimeSpan interval = TimeSpan.FromMilliseconds(500);
		await registry.RegisterWorkerAsync(Registration("worker", []) with { HeartbeatInterval = interval }, TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Task.Delay(interval * (WorkflowWorkerRegistryLimits.STALE_AFTER_INTERVALS + 1), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.True(Assert.Single(await ListWorkersAsync(registry).ConfigureAwait(false)).IsStale);

		Assert.True(await registry.HeartbeatWorkerAsync("worker", TestContext.Current.CancellationToken).ConfigureAwait(false));

		Assert.False(Assert.Single(await ListWorkersAsync(registry).ConfigureAwait(false)).IsStale);
	}

	/// <summary>A removed worker is gone, and removing one that is not there does nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RemoveWorkerAsync_ForgetsTheWorker()
	{
		IWorkflowWorkerRegistry registry = RequireWorkerRegistry();
		await registry.RegisterWorkerAsync(Registration("leaving", []), TestContext.Current.CancellationToken).ConfigureAwait(false);
		await registry.RegisterWorkerAsync(Registration("staying", []), TestContext.Current.CancellationToken).ConfigureAwait(false);

		await registry.RemoveWorkerAsync("leaving", TestContext.Current.CancellationToken).ConfigureAwait(false);
		await registry.RemoveWorkerAsync("leaving", TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal("staying", Assert.Single(await ListWorkersAsync(registry).ConfigureAwait(false)).WorkerId);
	}

	/// <summary>A registration beyond the limits is refused and keeps nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RegisterWorkerAsync_BeyondTheLimits_IsRefused()
	{
		IWorkflowWorkerRegistry registry = RequireWorkerRegistry();
		string longId = new('w', WorkflowWorkerRegistryLimits.MAX_WORKER_ID_LENGTH + 1);

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => registry.RegisterWorkerAsync(Registration(longId, []), TestContext.Current.CancellationToken)).ConfigureAwait(false);
		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => registry.RegisterWorkerAsync(
				Registration("worker", [Definition("Order") with { InputSchema = "not json" }]),
				TestContext.Current.CancellationToken)).ConfigureAwait(false);

		Assert.Empty(await ListWorkersAsync(registry).ConfigureAwait(false));
	}

	/// <summary>The steps a worker registered are listed with it, every member as given and in the order given.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkersAsync_AfterRegisteringSteps_ReturnsThemWithEveryMember()
	{
		IWorkflowWorkerRegistry registry = RequireWorkerRegistry();
		WorkflowStepDescriptor described = new()
		{
			Name = "billing/Send",
			Version = "V1",
			InputSchema = """{"type":"object","properties":{"to":{"type":"string","x-connection":"http"}}}""",
			OutputSchema = """{"type":"boolean"}""",
			Label = "Send a message",
			Description = "Posts one message.",
			ConnectionsMarked = true,
		};
		// Nothing but a name, and no version, which a registration without versions has.
		WorkflowStepDescriptor bare = new() { Name = "Echo", Version = string.Empty };

		await registry.RegisterWorkerAsync(Registration("worker-b", [Definition("Order")]) with { Steps = [described, bare] }, TestContext.Current.CancellationToken).ConfigureAwait(false);
		await registry.RegisterWorkerAsync(Registration("worker-a", [Definition("Order")]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		IReadOnlyList<WorkflowWorkerInfo> workers = await ListWorkersAsync(registry).ConfigureAwait(false);

		Assert.Equal(["worker-a", "worker-b"], workers.Select(worker => worker.WorkerId));
		// A registration without steps lists none, not those of another worker.
		Assert.Empty(workers[0].Steps);
		Assert.Equal([described, bare], workers[1].Steps);
		Assert.Equal("Order", Assert.Single(workers[1].Definitions).Name);
	}

	/// <summary>Registering an id again replaces its steps, with other steps or with none.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RegisterWorkerAsync_Again_ReplacesTheSteps()
	{
		IWorkflowWorkerRegistry registry = RequireWorkerRegistry();
		await registry.RegisterWorkerAsync(Registration("worker", []) with { Steps = [Step("Old"), Step("Gone")] }, TestContext.Current.CancellationToken).ConfigureAwait(false);

		await registry.RegisterWorkerAsync(Registration("worker", []) with { Steps = [Step("New")] }, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal([Step("New")], Assert.Single(await ListWorkersAsync(registry).ConfigureAwait(false)).Steps);

		await registry.RegisterWorkerAsync(Registration("worker", []), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Empty(Assert.Single(await ListWorkersAsync(registry).ConfigureAwait(false)).Steps);
	}

	/// <summary>A stale worker is still listed with its steps, as with its definitions.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkersAsync_OfAStaleWorker_StillReturnsItsSteps()
	{
		IWorkflowWorkerRegistry registry = RequireWorkerRegistry();
		TimeSpan interval = TimeSpan.FromMilliseconds(500);
		await registry.RegisterWorkerAsync(
			Registration("worker", [Definition("Order")]) with { HeartbeatInterval = interval, Steps = [Step("Send")] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Task.Delay(interval * (WorkflowWorkerRegistryLimits.STALE_AFTER_INTERVALS + 1), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowWorkerInfo worker = Assert.Single(await ListWorkersAsync(registry).ConfigureAwait(false));
		Assert.True(worker.IsStale);
		Assert.Equal("Order", Assert.Single(worker.Definitions).Name);
		Assert.Equal([Step("Send")], worker.Steps);
	}

	/// <summary>Gets the store's worker registry, or skips the test for a store without one.</summary>
	private IWorkflowWorkerRegistry RequireWorkerRegistry()
	{
		Assert.SkipWhen(Store is not IWorkflowWorkerRegistry, "The store does not implement IWorkflowWorkerRegistry.");
		return (IWorkflowWorkerRegistry)Store;
	}

	/// <summary>Builds a registration with a heartbeat interval long enough that nothing turns stale by itself.</summary>
	private static WorkflowWorkerRegistration Registration(string workerId, IReadOnlyList<WorkflowDefinitionDescriptor> definitions)
		=> new() { WorkerId = workerId, HeartbeatInterval = TimeSpan.FromMinutes(1), Definitions = definitions };

	/// <summary>Builds a workflow definition.</summary>
	private static WorkflowDefinitionDescriptor Definition(string name)
		=> new() { Kind = WorkflowDefinitionKind.Workflow, Name = name, Version = "V1" };

	/// <summary>Builds a step.</summary>
	private static WorkflowStepDescriptor Step(string name)
		=> new() { Name = name, Version = "V1" };

	/// <summary>Lists the workers, which a store with the facet can always say.</summary>
	private static async Task<IReadOnlyList<WorkflowWorkerInfo>> ListWorkersAsync(IWorkflowWorkerRegistry registry)
	{
		IReadOnlyList<WorkflowWorkerInfo>? workers = await registry.ListWorkersAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(workers);
		return workers;
	}
}
