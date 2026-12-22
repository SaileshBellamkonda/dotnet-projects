// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Patch;

/// <summary>
/// The operations of RFC 6902 section 4.
/// </summary>
public enum JsonPatchOperationKind
{
	/// <summary><c>add</c>: adds a member, inserts an array item or replaces the document.</summary>
	Add = 0,

	/// <summary><c>remove</c>: removes the value at the path.</summary>
	Remove,

	/// <summary><c>replace</c>: replaces the value at the path.</summary>
	Replace,

	/// <summary><c>move</c>: removes the value at <c>from</c> and adds it at the path.</summary>
	Move,

	/// <summary><c>copy</c>: adds a copy of the value at <c>from</c> at the path.</summary>
	Copy,

	/// <summary><c>test</c>: fails the patch unless the value at the path equals the given one.</summary>
	Test,
}
