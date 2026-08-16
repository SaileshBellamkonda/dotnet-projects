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

	/// <summary>Lists the workers, which a store with the facet can always say.</summary>
	private static async Task<IReadOnlyList<WorkflowWorkerInfo>> ListWorkersAsync(IWorkflowWorkerRegistry registry)
	{
		IReadOnlyList<WorkflowWorkerInfo>? workers = await registry.ListWorkersAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(workers);
		return workers;
	}
}
