// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// What a verb did to a feature.
/// </summary>
/// <remarks>
/// <para>
/// The four verbs of the builders map onto the actions: <c>Use</c> records <see cref="Selected"/> (or <see cref="Replaced"/> when it took the place of an earlier selection), <c>Add</c> records <see cref="Added"/>, <c>Remove</c>
/// records <see cref="Removed"/> and <c>Update</c> records <see cref="Updated"/>. The actions decide how the records add up to the effective view of the <see cref="FeatureCatalog"/>.
/// </para>
/// </remarks>
public enum FeatureAction
{
	/// <summary>An exclusive seam got its implementation.</summary>
	Selected = 0,

	/// <summary>An item was added to a seam that holds several.</summary>
	Added = 1,

	/// <summary>A selection or an item took the place of an earlier one.</summary>
	Replaced = 2,

	/// <summary>An item was removed.</summary>
	Removed = 3,

	/// <summary>An item that was already there was changed in place.</summary>
	Updated = 4,
}
