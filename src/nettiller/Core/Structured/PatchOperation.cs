// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// The operation of one entry of an RFC 6902 patch.
/// </summary>
internal enum PatchOperationKind
{
	/// <summary>An <c>add</c> operation.</summary>
	Add,

	/// <summary>A <c>remove</c> operation.</summary>
	Remove,

	/// <summary>A <c>replace</c> operation.</summary>
	Replace,
}

/// <summary>
/// One entry of the RFC 6902 patch that a comparison builds while it walks the documents, in the order the entries must be applied.
/// </summary>
/// <param name="Kind">The operation.</param>
/// <param name="Path">The pointer the operation addresses, in the old document after the operations before it were applied.</param>
/// <param name="Value">The value of an <c>add</c> or <c>replace</c> operation; not used by <c>remove</c>.</param>
internal readonly record struct PatchOperation(PatchOperationKind Kind, string Path, JsonNode? Value);
