// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The status counts of one model at one site.
/// </summary>
public sealed record LifecycleModelCount
{
	/// <summary>Gets the site.</summary>
	/// <value>The attribute <see cref="DeviceInventoryAttributes.SITE"/>, or <see langword="null"/> for the devices without one.</value>
	public string? Site { get; init; }

	/// <summary>Gets the manufacturer.</summary>
	/// <value>The manufacturer, or <see langword="null"/> for the devices without one.</value>
	public string? Manufacturer { get; init; }

	/// <summary>Gets the model.</summary>
	/// <value>The model, or <see langword="null"/> for the devices without one.</value>
	public string? Model { get; init; }

	/// <summary>Gets the counts.</summary>
	/// <value>The devices of this site and model, skipped devices included.</value>
	public required LifecycleStatusCounts Counts { get; init; }
}
