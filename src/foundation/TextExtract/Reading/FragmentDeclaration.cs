// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// A <c>fragment</c> line that the reader accepted: a named pattern that other patterns reference as <c>{{@NAME}}</c>.
/// </summary>
/// <remarks>
/// <para>
/// The checker fills the references and the expanded length of an accepted fragment. The expansion of a fragment is never stored:
/// it is built into the pattern that uses it, and only after the computed length of that pattern passed its check.
/// </para>
/// </remarks>
internal sealed class FragmentDeclaration
{
	/// <summary>Gets the fragment name as declared.</summary>
	internal required string Name { get; init; }

	/// <summary>Gets the 1-based line of the declaration.</summary>
	internal required int Line { get; init; }

	/// <summary>Gets the column of the name.</summary>
	internal required int NameColumn { get; init; }

	/// <summary>Gets the decoded pattern literal as written.</summary>
	internal required string Pattern { get; init; }

	/// <summary>Gets the column of the opening backtick of the pattern.</summary>
	internal required int PatternColumn { get; init; }

	/// <summary>Gets or sets the fragment references of the pattern, in the order they appear.</summary>
	internal IReadOnlyList<ReferenceItem> References { get; set; } = [];

	/// <summary>
	/// Gets or sets the number of characters of the pattern with its references expanded.
	/// </summary>
	internal long ExpandedLength { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the pattern is bad (empty, too long, or refused by a check), so that what
	/// references it is not expanded and reports nothing.
	/// </summary>
	internal bool IsRejected { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether a scanned pattern holds a reference with the exact name of the fragment.
	/// </summary>
	internal bool IsReferenced { get; set; }
}
