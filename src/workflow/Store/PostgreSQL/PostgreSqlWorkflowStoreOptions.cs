// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Configuration options for <see cref="PostgreSqlWorkflowStateStore"/> and <see cref="PostgreSqlWorkflowStore"/>.
/// </summary>
public sealed class PostgreSqlWorkflowStoreOptions
{
	/// <summary>The most rows one read of the schema's paged functions returns, whatever it is asked for.</summary>
	internal const int MAX_ROUTINE_PAGE_SIZE = 1000;

	/// <summary>
	/// Gets or sets the name of the hub this store instance is bound to. Required.
	/// </summary>
	/// <remarks>An empty or white space name is refused when the store is resolved.</remarks>
	public required string HubName { get; set; }

	/// <summary>
	/// Gets or sets a diagnostic identifier for the worker process holding this store's claims, recorded in
	/// <c>LOCKED_BY</c> columns for troubleshooting only — never used for correctness. Defaults to the current
	/// machine name and process ID.
	/// </summary>
	public string WorkerId { get; set; } = $"{Environment.MachineName}:{Environment.ProcessId}";

	/// <summary>
	/// Gets or sets how long a claimed workflow or step lease lasts before it becomes reclaimable by
	/// another worker, absent a renewal. Defaults to two minutes.
	/// </summary>
	/// <remarks>Must be above zero, or the store is refused when it is resolved.</remarks>
	public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);

	/// <summary>
	/// Gets or sets the most inbox messages one workflow or entity claim delivers at a time. Defaults to 100;
	/// zero or less removes the bound.
	/// </summary>
	/// <remarks>
	/// Bounds what a claim <em>ingests</em>, which is what keeps a batch's memory, the checkpoint transaction it
	/// produces and — for a durable entity — the number of operations applied under one lease all governed by a
	/// single number. Unbounded, a fan-out that signals one instance a hundred thousand times hands a worker
	/// every one of those payloads in a single array.
	/// <para>
	/// Nothing is lost by capping it. Messages beyond the bound stay in the inbox, and every write path
	/// recomputes an instance's visibility from a fresh scan of that inbox, so the remainder re-reveals the
	/// instance as soon as this claim checkpoints — the next claim simply picks up where this one stopped.
	/// </para>
	/// <para>
	/// The bound does not apply to a finished instance, which is only claimed to be revived: that claim delivers
	/// every message that is due, so that the request reviving it is never left behind older dead letters.
	/// </para>
	/// </remarks>
	public int MaxMessagesPerClaim { get; set; } = 100;

	/// <summary>
	/// Gets or sets the most rows one paged read returns, however many the caller asks for. Defaults to 1000, which is
	/// also the most the schema's functions return.
	/// </summary>
	/// <value>A number from 1 to 1000.</value>
	/// <remarks>
	/// Bounds the pages of the workflow, entity, child workflow, approval and log reads, the entity backlog and the recent
	/// runs. A read that returns a continuation token returns one when the bounded page is full. A log read has no token:
	/// a caller that continues from the last sequence number must not take a page shorter than it asked for as the end.
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value set is less than 1, or more than 1000.</exception>
	public int MaxPageSize
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MAX_ROUTINE_PAGE_SIZE);
			field = value;
		}
	} = MAX_ROUTINE_PAGE_SIZE;

	/// <summary>
	/// Gets or sets a value indicating whether <see cref="PostgreSqlWorkflowStore"/> listens for <c>LISTEN</c>/
	/// <c>NOTIFY</c> work-available signals. When <see langword="false"/>, <see cref="IWorkAvailableSignal.WaitForWorkAsync"/>
	/// degrades to a plain delay for the requested timeout — correctness never depends on a signal arriving.
	/// Defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// Governs the workers' wake-up only. The store's change feed (<see cref="IWorkflowChangeFeed"/>) has a connection of
	/// its own, opened by the first watch, and does not depend on this switch.
	/// </remarks>
	public bool EnableListenNotify { get; set; } = true;

	/// <summary>
	/// Gets or sets how many months before the current UTC month <see cref="IWorkflowStoreMaintenance.RunMaintenanceAsync"/>
	/// ensures <c>WORKFLOW.EXECUTIONS</c>/<c>WORKFLOW.HISTORY</c> partitions exist for. Defaults to one month.
	/// </summary>
	/// <remarks>Must not be negative, or the store is refused when it is resolved.</remarks>
	public int PartitionMonthsBack { get; set; } = 1;

	/// <summary>
	/// Gets or sets how many months after the current UTC month <see cref="IWorkflowStoreMaintenance.RunMaintenanceAsync"/>
	/// ensures <c>WORKFLOW.EXECUTIONS</c>/<c>WORKFLOW.HISTORY</c> partitions exist for. Defaults to three months.
	/// </summary>
	/// <remarks>Must not be negative, or the store is refused when it is resolved.</remarks>
	public int PartitionMonthsAhead { get; set; } = 3;

	/// <summary>
	/// Gets or sets how long a monthly partition is retained, measured back from the current UTC month, before
	/// <see cref="IWorkflowStoreMaintenance.RunMaintenanceAsync"/> detaches and drops it (skipping any partition still
	/// holding a non-terminal instance). Defaults to 90 days.
	/// </summary>
	/// <remarks>Must be above zero, or the store is refused when it is resolved.</remarks>
	public TimeSpan PartitionRetention { get; set; } = TimeSpan.FromDays(90);

	/// <summary>
	/// Gets or sets how long a worker that has gone silent stays in the worker registry, listed as stale, before
	/// <see cref="IWorkflowStoreMaintenance.RunMaintenanceAsync"/> removes it. Defaults to one day.
	/// </summary>
	/// <remarks>
	/// A worker is never removed before it is stale, however short this is. Must be above zero, or the store is refused when it
	/// is resolved.
	/// </remarks>
	public TimeSpan WorkerRetention { get; set; } = TimeSpan.FromDays(1);

	/// <summary>
	/// Gets or sets how many <c>INSTANCES</c> rows <see cref="IWorkflowStoreMaintenance.RunMaintenanceAsync"/> purges
	/// per call to <c>WORKFLOW.SP_PURGE_PARTITION_INSTANCES</c>/<c>WORKFLOW.SP_DELETE_HEADLESS_INSTANCES</c>. Defaults
	/// to 500.
	/// </summary>
	/// <remarks>
	/// Bounds each individual statement's lock duration and result-set size, not the total amount purged per
	/// maintenance pass — both routines are called repeatedly, batch after batch, until a batch reports zero
	/// remaining candidates.
	/// <para>Must be above zero, or the store is refused when it is resolved.</para>
	/// </remarks>
	public int PartitionPurgeBatchSize { get; set; } = 500;
}
