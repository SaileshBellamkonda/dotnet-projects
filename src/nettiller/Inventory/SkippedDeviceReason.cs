// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Why a source left a device out of its listing. The list is closed.
/// </summary>
public enum SkippedDeviceReason
{
	/// <summary>The record of the device could not be read.</summary>
	Unreadable = 0,

	/// <summary>The device has no name.</summary>
	MissingName = 1,

	/// <summary>The device has no address that can be used.</summary>
	MissingAddress = 2,

	/// <summary>A field holds text that <see cref="InventoryFieldRules"/> refuses, or a value that cannot become a device target.</summary>
	InvalidField = 3,

	/// <summary>The host of the device is not on the allow list of the source.</summary>
	HostNotAllowed = 4,

	/// <summary>The status of the device is not one the source lists.</summary>
	StatusExcluded = 5,

	/// <summary>The name of the device stands more than once, so nobody can say which device a caller means by it.</summary>
	DuplicateName = 6,
}
