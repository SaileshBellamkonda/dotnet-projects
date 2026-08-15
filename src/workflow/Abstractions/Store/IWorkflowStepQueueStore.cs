// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Reads the step queue, to tell which of an instance's scheduled steps a worker is running and which still wait for one.
/// </summary>
/// <remarks>
/// An optional facet, like <see cref="IWorkflowInsightsStore"/>: the engine never calls it, so a provider without it runs
/// workflows exactly as one with it. History records that a step was scheduled, not whether a worker has it, so a host
/// without the facet reports that as unknown.
/// </remarks>
public interface IWorkflowStepQueueStore
{
	/// <summary>Gets the step messages the queue holds for an instance.</summary>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with one entry per message queued by any execution of the instance, empty when there is none, or
	/// <see langword="null"/> when this store cannot say, as a proxy for a store without this facet cannot.
	/// </returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>
	/// A read only: it claims no message and changes none, so it never delays or repeats a step. A step is queued from the
	/// checkpoint that schedules it until <see cref="IWorkflowStore.CompleteStepAsync"/> removes it, whatever its
	/// execution has done in the meantime.
	/// </remarks>
	Task<IReadOnlyList<WorkflowStepQueueEntry>?> GetStepQueueAsync(string instanceId, CancellationToken cancellationToken = default);
}
