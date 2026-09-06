// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// How many items a seam holds and how they relate: the kind of a seam decides which verb fits it and how its records add up.
/// </summary>
/// <remarks>
/// <para>
/// <c>Use</c> selects the implementation of an exclusive seam or of an exclusive-per-key seam. <c>Add</c>, <c>Remove</c> and <c>Update</c> work on keyed, multi and ordered seams. The kind of each well-known seam is read with
/// <see cref="FeatureSeams.KindOf"/>; a seam of a package that is not well known has no kind, and its items are additive.
/// </para>
/// </remarks>
public enum SeamKind
{
	/// <summary>Exactly one implementation is active: in each credential domain for a domain feature, in the container for a container feature.</summary>
	Exclusive = 0,

	/// <summary>
	/// One implementation is active for each partition: the credential domain for a domain feature (the session protocol of a domain), the key for a container feature (the template engine of a format).
	/// </summary>
	ExclusivePerKey = 1,

	/// <summary>One item for each key.</summary>
	Keyed = 2,

	/// <summary>Any number of items.</summary>
	Multi = 3,

	/// <summary>Any number of items, with a defined order.</summary>
	Ordered = 4,
}
