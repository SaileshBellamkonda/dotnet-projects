// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Keeps which workers serve a hub, what each of them can run, and when each was last heard from.
/// </summary>
/// <remarks>
/// An optional facet, like <see cref="IWorkflowStepQueueStore"/>: no dispatch decision depends on it, so a provider
/// without it runs workflows exactly as one with it, and a host reports workers and definitions as unavailable.
/// <para>
/// <strong>What a worker says is not trusted.</strong> A provider refuses a registration
/// <see cref="WorkflowWorkerRegistryLimits.Validate"/> finds fault with.
/// </para>
/// <para>
/// <strong>It is a directory, not a lease.</strong> Nothing is assigned to a worker because it is listed, and the id a
/// claim records says nothing about this registry: a claim made over HTTP records the host that serves it.
/// </para>
/// <para>
/// A stale worker stays listed until it removes itself, the hub is deleted, or the provider's own upkeep reclaims it.
/// Deleting the hub removes every worker of it.
/// </para>
/// </remarks>
public interface IWorkflowWorkerRegistry
{
	/// <summary>Records a worker, replacing whatever was kept under the same id, and counts as hearing from it.</summary>
	/// <param name="registration">The worker's id, heartbeat interval and definitions.</param>
	/// <param name="cancellationToken">A token to observe while registering.</param>
	/// <returns>A task that completes once the worker is recorded, or once a proxy learns that it cannot be.</returns>
	/// <exception cref="ArgumentException"><paramref name="registration"/> exceeds the limits or is otherwise invalid.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default);

	/// <summary>Records that a registered worker is still there.</summary>
	/// <param name="workerId">The worker's id.</param>
	/// <param name="cancellationToken">A token to observe while recording.</param>
	/// <returns>
	/// A task completing with <see langword="true"/> when the worker is known, or with <see langword="false"/> when it is
	/// not, in which case it should register again.
	/// </returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default);

	/// <summary>Forgets a worker. Does nothing when it is not known.</summary>
	/// <param name="workerId">The worker's id.</param>
	/// <param name="cancellationToken">A token to observe while removing.</param>
	/// <returns>A task that completes once the worker is gone.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default);

	/// <summary>Lists the workers of the hub, ordered by id, the stale ones included.</summary>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the workers, empty when there is none, or <see langword="null"/> when this store cannot say,
	/// as a proxy for a store without this facet cannot.
	/// </returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default);
}
