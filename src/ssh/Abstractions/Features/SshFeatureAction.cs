// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Features;

/// <summary>
/// What a verb did.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshFeatureAction
{
	/// <summary>An implementation of an exclusive seam was selected.</summary>
	Selected = 0,

	/// <summary>An item was added.</summary>
	Added = 1,

	/// <summary>A selection took the place of an earlier one.</summary>
	Replaced = 2,

	/// <summary>An item was removed.</summary>
	Removed = 3,

	/// <summary>An item was changed in place.</summary>
	Updated = 4,
}
