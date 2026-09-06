// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// How the order of the elements of a list is treated by <see cref="StructuredDiff"/> and <see cref="StructuredSnapshot"/> when the list has no key entry in <see cref="StructuredDiffOptions.KeyPaths"/>.
/// </summary>
/// <remarks>
/// <para>
/// The mode applies to every list of the document that no key entry selects, whatever its depth. A list that a key entry selects is always compared by key, whatever the mode says.
/// </para>
/// </remarks>
public enum StructuredListMode
{
	/// <summary>Elements are paired by their position: the first with the first, the second with the second. A surplus element is added or removed.</summary>
	Positional = 0,

	/// <summary>Elements have no order: two lists are equal when they hold the same elements the same number of times. The leftovers are added or removed, never changed.</summary>
	Unordered = 1,
}
