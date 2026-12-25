// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The replacement report: every device an inventory listed or skipped with its support status, and everything that says why the report may be incomplete.
/// </summary>
public sealed record LifecycleReport
{
	/// <summary>Gets the date the statuses hold for.</summary>
	/// <value>The UTC date of the run.</value>
	public required DateOnly Date { get; init; }

	/// <summary>Gets the warning window.</summary>
	/// <value>In months, as <see cref="LifecycleReportOptions.WarningMonths"/>.</value>
	public required int WarningMonths { get; init; }

	/// <summary>Gets the inventory the devices come from.</summary>
	/// <value>The name of the inventory source.</value>
	public required string InventorySource { get; init; }

	/// <summary>Gets the lifecycle sources that were asked.</summary>
	/// <value>Their names, in order of priority.</value>
	public required IReadOnlyList<string> LifecycleSources { get; init; }

	/// <summary>Gets the listed devices.</summary>
	/// <value>In the order of the inventory.</value>
	public required IReadOnlyList<LifecycleReportDevice> Devices { get; init; }

	/// <summary>Gets the skipped devices.</summary>
	/// <value>In the order of the inventory; empty by default.</value>
	public IReadOnlyList<LifecycleReportSkippedDevice> SkippedDevices { get; init; } = [];

	/// <summary>Gets the number of devices of each status.</summary>
	/// <value>Listed and skipped devices together.</value>
	public required LifecycleStatusCounts Counts { get; init; }

	/// <summary>Gets the counts per site and model.</summary>
	/// <value>One item for each site and model that a device has; empty by default.</value>
	public IReadOnlyList<LifecycleModelCount> ModelCounts { get; init; } = [];

	/// <summary>Gets the dates on which lifecycle sources disagree.</summary>
	/// <value>Empty by default.</value>
	public IReadOnlyList<LifecycleDateConflict> DateConflicts { get; init; } = [];

	/// <summary>Gets the rows the lifecycle sources skipped.</summary>
	/// <value>In the order of the sources; empty by default.</value>
	public IReadOnlyList<SkippedLifecycleRow> SkippedRows { get; init; } = [];

	/// <summary>Gets the merges of inventory entries with different hosts.</summary>
	/// <value><see cref="InventoryListing.MergeConflicts"/>; empty by default.</value>
	public IReadOnlyList<InventoryMergeConflict> MergeConflicts { get; init; } = [];

	/// <summary>Gets the inventory sources that could not be read.</summary>
	/// <value><see cref="InventoryListing.FailedSources"/>; empty by default.</value>
	public IReadOnlyList<FailedInventorySource> FailedSources { get; init; } = [];

	/// <summary>Gets the filters that servers applied to the inventory.</summary>
	/// <value><see cref="InventoryListing.ServerFilters"/>; empty by default.</value>
	public IReadOnlyList<InventoryServerFilter> ServerFilters { get; init; } = [];

	/// <summary>Gets whether the inventory listing is older than it should be.</summary>
	/// <value><see cref="InventoryListing.IsStale"/>; <see langword="false"/> by default.</value>
	public bool IsStale { get; init; }
}
