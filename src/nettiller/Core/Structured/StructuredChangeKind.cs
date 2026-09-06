// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// What happened to a node between the old and the new document.
/// </summary>
/// <remarks>
/// <para>
/// A node that is present in both documents and differs is <see cref="Changed"/>. A member whose value is the JSON null is present, so a member that went from the JSON null to absent is
/// <see cref="Removed"/> and one that went from absent to the JSON null is <see cref="Added"/>.
/// </para>
/// </remarks>
public enum StructuredChangeKind
{
	/// <summary>The node exists only in the new document.</summary>
	Added = 0,

	/// <summary>The node exists only in the old document.</summary>
	Removed = 1,

	/// <summary>The node exists in both documents with different content, or with a different JSON type.</summary>
	Changed = 2,
}
