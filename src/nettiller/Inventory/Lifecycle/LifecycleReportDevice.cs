// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A listed device of a <see cref="LifecycleReport"/>.
/// </summary>
/// <remarks>
/// <para>The text comes from the inventory and is untrusted: a writer escapes it for its format.</para>
/// </remarks>
public sealed record LifecycleReportDevice
{
	/// <summary>Gets the name of the device.</summary>
	/// <value>The name of the inventory entry.</value>
	public required string Name { get; init; }

	/// <summary>Gets the stable key of the device.</summary>
	/// <value>The key of the inventory entry, or <see langword="null"/>.</value>
	public string? DeviceKey { get; init; }

	/// <summary>Gets the manufacturer of the hardware.</summary>
	/// <value>The attribute <see cref="DeviceInventoryAttributes.MANUFACTURER"/>, or <see langword="null"/>.</value>
	public string? Manufacturer { get; init; }

	/// <summary>Gets the hardware model.</summary>
	/// <value>The attribute <see cref="DeviceInventoryAttributes.MODEL"/>, or <see langword="null"/>.</value>
	public string? Model { get; init; }

	/// <summary>Gets the part number.</summary>
	/// <value>The attribute <see cref="DeviceInventoryAttributes.PART_NUMBER"/>, or <see langword="null"/>.</value>
	public string? PartNumber { get; init; }

	/// <summary>Gets the site of the device.</summary>
	/// <value>The attribute <see cref="DeviceInventoryAttributes.SITE"/>, or <see langword="null"/>.</value>
	public string? Site { get; init; }

	/// <summary>Gets the status of the device.</summary>
	/// <value>The assessment on the date of the report.</value>
	public required LifecycleAssessment Lifecycle { get; init; }
}
