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
	/// <summary>The row could not be read, such as a CSV row with another number of fields than the header or a JSON item that is not an object.</summary>
	Unreadable = 0,

	/// <summary>The row names no manufacturer.</summary>
	MissingManufacturer = 1,

	/// <summary>The row names no model.</summary>
	MissingModel = 2,

	/// <summary>A field holds a value that cannot be used, such as a date that is none, a value of the wrong type or a text with a control character.</summary>
	InvalidField = 3,
}
