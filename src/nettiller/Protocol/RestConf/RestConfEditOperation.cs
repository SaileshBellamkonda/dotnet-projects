// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The operation of one edit of a YANG Patch.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8072 section 2.5.</para>
/// </remarks>
public enum RestConfEditOperation
{
	/// <summary><c>create</c>.</summary>
	Create = 0,

	/// <summary><c>delete</c>.</summary>
	Delete = 1,

	/// <summary><c>insert</c>.</summary>
	Insert = 2,

	/// <summary><c>merge</c>.</summary>
	Merge = 3,

	/// <summary><c>move</c>.</summary>
	Move = 4,

	/// <summary><c>replace</c>.</summary>
	Replace = 5,

	/// <summary><c>remove</c>.</summary>
	Remove = 6,
}
