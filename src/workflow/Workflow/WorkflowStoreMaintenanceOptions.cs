// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Tuning for the opt-in periodic maintenance hosted service registered by
/// <see cref="WorkflowServiceCollectionExtensions.AddWorkflowStoreMaintenance"/>.
/// </summary>
/// <remarks>
/// Two independent kinds of upkeep, either of which a host may disable: provider-specific housekeeping (whatever
/// <see cref="Store.IWorkflowStoreMaintenance.RunMaintenanceAsync"/> does for the registered store — for
/// PostgreSQL, partition provisioning and retention) via <see cref="RunStoreMaintenance"/>, and terminal-instance
/// retention (a bounded, batched <see cref="Store.IWorkflowStateStore.PurgeInstancesAsync"/> loop) via
/// <see cref="TerminalRetention"/>.
/// <para>
/// <strong>Retention keys on creation time, not completion time.</strong> <see cref="Store.WorkflowPurgeFilter.CreatedTimeFrom"/>/
/// <see cref="Store.WorkflowPurgeFilter.CreatedTimeTo"/> bound an execution's <c>EXECUTION_CREATED_AT</c>, which
/// for a long-running instance can be far earlier than when it actually finished — a workflow started a year ago
/// and completed yesterday is purged by <see cref="TerminalRetention"/> measured from a year ago, not from
/// yesterday. A host that wants completion-time retention instead must purge through
/// <see cref="Store.IWorkflowStateStore.PurgeInstancesAsync"/> directly, filtered some other way.
/// </para>
/// </remarks>
public sealed class WorkflowStoreMaintenanceOptions
{
	/// <summary>The terminal statuses <see cref="PurgeStatuses"/> defaults to.</summary>
	/// <remarks>Purging a non-terminal instance destroys the history its next turn would replay from — the same set <c>WorkflowEndpoints</c>'s own single-instance purge guard uses.</remarks>
	private static readonly WorkflowStatus[] _defaultPurgeStatuses =
	[
		WorkflowStatus.Completed,
		WorkflowStatus.Failed,
		WorkflowStatus.Canceled,
		WorkflowStatus.Terminated,
	];

	/// <summary>Gets or sets how often a maintenance round runs. Defaults to one hour.</summary>
	public TimeSpan Interval { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets or sets how long the hosted service waits after starting before its first round. Defaults to one minute.</summary>
	/// <remarks>A brief delay past process startup, so maintenance never competes with the rest of a host's own startup work for the store connection.</remarks>
	public TimeSpan InitialDelay { get; set; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets or sets whether each round calls <see cref="Store.IWorkflowStoreMaintenance.RunMaintenanceAsync"/> on the registered store, when it implements that interface. Defaults to <see langword="true"/>.</summary>
	/// <remarks>A store that does not implement <see cref="Store.IWorkflowStoreMaintenance"/> is silently skipped either way — this only controls whether one that <em>does</em> implement it is actually called.</remarks>
	public bool RunStoreMaintenance { get; set; } = true;

	/// <summary>Gets or sets how far back from now an instance's creation time must fall before it is purged, or <see langword="null"/> to disable terminal-instance retention entirely. Defaults to <see langword="null"/>.</summary>
	public TimeSpan? TerminalRetention { get; set; }

	/// <summary>Gets or sets the most instances one purge call deletes. Defaults to 500.</summary>
	public int PurgeBatchSize { get; set; } = 500;

	/// <summary>Gets or sets the most purge batches one round runs before yielding to the next scheduled interval. Defaults to 20.</summary>
	/// <remarks>Bounds one round's total work against a large backlog; a backlog wider than <see cref="MaxPurgeBatchesPerRound"/> × <see cref="PurgeBatchSize"/> simply drains further at the next interval.</remarks>
	public int MaxPurgeBatchesPerRound { get; set; } = 20;

	/// <summary>Gets or sets the statuses <see cref="TerminalRetention"/> purges. Defaults to every terminal status.</summary>
	/// <remarks>Deliberately settable rather than fixed, so a host can retain one terminal status (e.g. <see cref="WorkflowStatus.Failed"/>, for post-mortem) longer by excluding it here and purging it separately on its own schedule.</remarks>
	public IReadOnlyList<WorkflowStatus> PurgeStatuses { get; set; } = _defaultPurgeStatuses;
}
