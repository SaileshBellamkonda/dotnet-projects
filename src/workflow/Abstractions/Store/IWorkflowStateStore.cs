// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Reads durable workflow state: instance snapshots, history, and the query and purge surfaces built on them.
/// </summary>
/// <remarks>
/// The read half of the state/transport split. Separated from
/// <see cref="IWorkflowMessageTransport"/> because the two have genuinely different consistency requirements —
/// state is queried by dashboards and APIs that tolerate staleness, whereas transport is the hot path replay
/// correctness depends on — and because a provider may serve them from different systems, bridged by a
/// transactional outbox.
/// </remarks>
public interface IWorkflowStateStore
{
	/// <summary>Gets one execution's current state.</summary>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="executionId">The execution to read, or <see langword="null"/> for the instance's current execution.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the state, or <see langword="null"/> if no such instance or execution exists.</returns>
	Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default);

	/// <summary>Gets the state of every execution an instance has had.</summary>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with one entry per execution, most recent first; empty if no such instance exists.</returns>
	/// <remarks>
	/// An instance gains an execution on every continue-as-new and every rewind, so this is the audit view of a long-running
	/// chain. A store may bound it to the newest executions: the PostgreSQL store returns 1000 at most.
	/// </remarks>
	Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Gets one execution's history, in order.</summary>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="executionId">The execution to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the history events, still serialized; empty if no such execution exists.</returns>
	/// <remarks>Ordered by sequence number, which replay depends on absolutely — history applied out of order is history rewritten.</remarks>
	Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default);

	/// <summary>Queries instances.</summary>
	/// <param name="query">The filters and paging to apply.</param>
	/// <param name="cancellationToken">A token to observe while querying.</param>
	/// <returns>A task completing with one page of results.</returns>
	/// <exception cref="Exceptions.ContinuationTokenMismatchException"><see cref="WorkflowQuery.ContinuationToken"/> was issued for the other <see cref="WorkflowQuery.SortDescending"/> order.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default);

	/// <summary>Counts the workflows matching a filter, grouped by run status.</summary>
	/// <param name="query">The filter to count against. Its paging properties are ignored.</param>
	/// <param name="cancellationToken">A token to observe while counting.</param>
	/// <returns>A task completing with the per-status counts.</returns>
	/// <remarks>
	/// <strong>Takes <see cref="WorkflowQuery"/> rather than a filter type of its own, deliberately.</strong> The
	/// count exists to accompany a query, so it must honour exactly the same predicates — a second filtering
	/// vocabulary would drift from the first, and the symptom would be totals that quietly disagree with the rows
	/// they sit above.
	/// <para>
	/// <see cref="WorkflowQuery.PageSize"/> and <see cref="WorkflowQuery.ContinuationToken"/> describe a page, not
	/// a filter, and are ignored. A store that honoured either would return the size of one page instead of the
	/// size of the result set, which is the one number a caller cannot get any other way.
	/// </para>
	/// </remarks>
	Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default);

	/// <summary>Permanently deletes the instances a filter selects.</summary>
	/// <param name="filter">Which instances to delete.</param>
	/// <param name="cancellationToken">A token to observe while purging.</param>
	/// <returns>A task completing with what was deleted.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>Unrecoverable. See <see cref="WorkflowPurgeFilter"/> for why the filter is deliberately narrow.</remarks>
	Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default);
}
