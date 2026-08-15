// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Reads the figures and slices a monitoring view needs: an entity total, a creation and completion trend, a history
/// read a page at a time, the recent runs of one workflow, and the child workflows of one instance.
/// </summary>
/// <remarks>
/// An optional facet, like <see cref="IWorkflowEntityStore"/>: the engine never calls it, so a provider without it
/// runs workflows exactly as one with it. A host reports the features that need it as unavailable instead.
/// </remarks>
public interface IWorkflowInsightsStore
{
	/// <summary>Counts the entities a query matches.</summary>
	/// <param name="query">The filter to count against. Its paging and state properties are ignored.</param>
	/// <param name="cancellationToken">A token to observe while counting.</param>
	/// <returns>A task completing with the number of entities <see cref="IWorkflowEntityStore.QueryEntitiesAsync"/> would return across every page.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<long> CountEntitiesAsync(WorkflowEntityQuery query, CancellationToken cancellationToken = default);

	/// <summary>Counts workflows created and completed in each interval of a time range.</summary>
	/// <param name="query">The range, the interval and the filters.</param>
	/// <param name="cancellationToken">A token to observe while counting.</param>
	/// <returns>A task completing with the intervals in order. An interval with nothing in it may be omitted.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>
	/// Counts each instance's current execution and never an entity, which is what
	/// <see cref="IWorkflowStateStore.CountAsync"/> counts with <see cref="WorkflowQuery.ExcludeEntities"/> set, so a
	/// chart and the totals beside it agree. Hidden instances are counted only with
	/// <see cref="WorkflowTrendQuery.IncludeHidden"/>, as that count counts them only with
	/// <see cref="WorkflowQuery.IncludeHidden"/>.
	/// </remarks>
	Task<IReadOnlyList<WorkflowTrendBucket>> GetTrendAsync(WorkflowTrendQuery query, CancellationToken cancellationToken = default);

	/// <summary>Gets part of one execution's history, in order.</summary>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="executionId">The execution to read.</param>
	/// <param name="afterSequence">Only events with a higher sequence number are returned, or <see langword="null"/> to start at the first.</param>
	/// <param name="pageSize">The most events to return, or <see langword="null"/> for every remaining one.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the events, still serialized; empty if no such execution exists or nothing follows <paramref name="afterSequence"/>.</returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>
	/// A read for display. Replay uses <see cref="IWorkflowStateStore.GetHistoryEventsAsync"/>, which always returns
	/// the whole history.
	/// </remarks>
	Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryPageAsync(
		string instanceId,
		string executionId,
		long? afterSequence,
		int? pageSize,
		CancellationToken cancellationToken = default);

	/// <summary>Gets the recent runs of one workflow: the current execution of the newest instances that have its name.</summary>
	/// <param name="name">The workflow name, matched whole and with regard to case.</param>
	/// <param name="count">The most runs to return. Must be positive.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the runs, newest first by when the execution was created, ties broken by instance id in the
	/// same direction; empty if no instance has the name. Inputs, outputs and failure details are not read.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is zero or negative.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>
	/// A durable entity is never a run, and an execution another one has superseded is not listed. Hidden instances are
	/// left out; <see cref="GetRecentRunsAsync(string, int, bool, CancellationToken)"/> can include them.
	/// </remarks>
	Task<IReadOnlyList<WorkflowSnapshot>> GetRecentRunsAsync(string name, int count, CancellationToken cancellationToken = default);

	/// <summary>Gets the recent runs of one workflow, with or without the hidden instances that have its name.</summary>
	/// <param name="name">The workflow name, matched whole and with regard to case.</param>
	/// <param name="count">The most runs to return. Must be positive.</param>
	/// <param name="includeHidden">Whether hidden instances are listed too.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the runs, newest first by when the execution was created, ties broken by instance id in the
	/// same direction; empty if no instance that may be listed has the name. Inputs, outputs and failure details are not
	/// read.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is zero or negative.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>A durable entity is never a run, and an execution another one has superseded is not listed.</remarks>
	Task<IReadOnlyList<WorkflowSnapshot>> GetRecentRunsAsync(string name, int count, bool includeHidden, CancellationToken cancellationToken = default);

	/// <summary>Gets a page of the direct child workflows of one instance, started by the executions named.</summary>
	/// <param name="parentInstanceId">The parent instance.</param>
	/// <param name="parentExecutionIds">The executions of the parent whose children are wanted. Must not be empty.</param>
	/// <param name="pageSize">The most children to return. Must be positive.</param>
	/// <param name="continuationToken">The token continuing a previous page, or <see langword="null"/> to start at the first.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the children's current executions whose parent execution is one of
	/// <paramref name="parentExecutionIds"/>, oldest first by when the execution was created, ties broken by instance id.
	/// Inputs, outputs and failure details are not read.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="parentInstanceId"/> or <paramref name="parentExecutionIds"/> is empty.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="parentInstanceId"/> or <paramref name="parentExecutionIds"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="pageSize"/> is zero or negative.</exception>
	/// <exception cref="Exceptions.ContinuationTokenMismatchException"><paramref name="continuationToken"/> was issued for another list.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>
	/// Grandchildren are not included. A child is listed from its creation, before it has run a turn: the message that
	/// starts it carries the parent in its <see cref="WorkflowInstanceBootstrap"/>, and the store writes it with the
	/// instance. The first checkpoint of the child may replace that parent; later ones keep it.
	/// A hidden child is listed like any other.
	/// </remarks>
	Task<WorkflowQueryResult> QueryChildWorkflowsAsync(
		string parentInstanceId,
		IReadOnlyList<string> parentExecutionIds,
		int pageSize,
		string? continuationToken,
		CancellationToken cancellationToken = default);
}
