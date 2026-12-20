// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Where an entry of a list that the user orders goes: the <c>insert</c> query parameter and the <c>where</c> member of a YANG Patch edit.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 4.8.5 and RFC 8072 section 2.5.</para>
/// </remarks>
public enum RestConfInsertPosition
{
	/// <summary>At the start.</summary>
	First = 0,

	/// <summary>At the end, which is the default of the protocol.</summary>
	Last = 1,

	/// <summary>Before the entry that the point names.</summary>
	Before = 2,

	/// <summary>After the entry that the point names.</summary>
	After = 3,
}
