// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Keeps the log entries written while an instance's workflow and steps run, so that they can be read back per
/// execution.
/// </summary>
/// <remarks>
/// An optional facet, like <see cref="IWorkflowStepQueueStore"/>: no dispatch decision depends on it, so a provider
/// without it runs workflows exactly as one with it, and a host reports logs as unavailable.
/// <para>
/// <strong>What a provider guarantees.</strong> Entries of one execution are numbered from one in the order they are
/// appended, and become readable in that order, so a reader that remembers the last number it saw misses nothing.
/// Purging an instance, replacing a finished one with a new one of the same id, and deleting the hub remove its entries,
/// those of every execution it has had included. An append for an instance or an execution that does not exist stores
/// nothing.
/// </para>
/// <para>
/// <strong>Both limits are applied by the provider.</strong> An entry's text is cut to
/// <see cref="WorkflowLogAppendRequest.MaxEntryBytes"/>. Once an execution holds
/// <see cref="WorkflowLogAppendRequest.MaxEntriesPerExecution"/> entries, the first one beyond that is replaced by a
/// single marker (<see cref="WorkflowLogLimits.LimitReached"/>) and the execution takes no entry after it.
/// </para>
/// </remarks>
public interface IWorkflowLogStore
{
	/// <summary>Appends entries to one execution's log.</summary>
	/// <param name="request">The execution, the entries in order, and the limits to apply.</param>
	/// <param name="cancellationToken">A token to observe while appending.</param>
	/// <returns>A task that completes once the entries are stored or dropped.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>
	/// Not part of a checkpoint: entries are written separately, and losing them never changes what a workflow does.
	/// </remarks>
	Task AppendLogsAsync(WorkflowLogAppendRequest request, CancellationToken cancellationToken = default);

	/// <summary>Reads part of one execution's log, oldest first.</summary>
	/// <param name="query">The execution, the cursor and the filters.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the matching entries in sequence order, at most a page of them; empty if there is none; or
	/// <see langword="null"/> when this store cannot say, as a proxy for a store without this facet cannot.
	/// </returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<IReadOnlyList<WorkflowLogEntry>?> GetLogsAsync(WorkflowLogQuery query, CancellationToken cancellationToken = default);
}
