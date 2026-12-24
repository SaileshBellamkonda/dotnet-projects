// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A device the inventory read but did not list, with the status its hardware has all the same.
/// </summary>
public sealed record LifecycleReportSkippedDevice
{
	/// <summary>Gets the skipped device.</summary>
	/// <value>The entry of <see cref="InventoryListing.SkippedDevices"/>, with its reason.</value>
	public required SkippedDevice Device { get; init; }

	/// <summary>Gets the status of the device.</summary>
	/// <value>The assessment of the hardware named by <see cref="SkippedDevice.Attributes"/>; <see cref="LifecycleStatus.Unknown"/> when they name none.</value>
	public required LifecycleAssessment Lifecycle { get; init; }
}
