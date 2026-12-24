// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Why a lifecycle source left a row out of its listing. The list is closed.
/// </summary>
public enum SkippedLifecycleRowReason
{
	/// <summary>The row could not be read.</summary>
	Unreadable = 0,

	/// <summary>The row names no manufacturer.</summary>
	MissingManufacturer = 1,

	/// <summary>The row names no model.</summary>
	MissingModel = 2,

	/// <summary>A field holds a value that cannot be used, such as a date that is none or a text that <see cref="InventoryFieldRules"/> refuses.</summary>
	InvalidField = 3,
}
