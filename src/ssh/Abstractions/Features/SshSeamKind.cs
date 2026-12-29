// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Features;

/// <summary>
/// How many features a seam takes.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshSeamKind
{
	/// <summary>Exactly one is active.</summary>
	Exclusive = 0,

	/// <summary>One is active for each key.</summary>
	ExclusivePerKey = 1,

	/// <summary>One item for each key.</summary>
	Keyed = 2,

	/// <summary>Any number of items.</summary>
	Multi = 3,

	/// <summary>Any number of items whose order matters.</summary>
	Ordered = 4,
}
