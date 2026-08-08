// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// A field line that the reader accepted, with the positions that later checks report at.
/// </summary>
internal sealed class FieldDeclaration
{
	/// <summary>Gets the field name as declared.</summary>
	internal required string Name { get; init; }

	/// <summary>Gets the 1-based line of the declaration.</summary>
	internal required int Line { get; init; }

	/// <summary>Gets the column of the name.</summary>
	internal required int NameColumn { get; init; }

	/// <summary>Gets the decoded pattern literal as written.</summary>
	internal required string Pattern { get; init; }

	/// <summary>
	/// Gets or sets the pattern of the field with the fragments it references expanded, set by the checker; <see langword="null"/>
	/// while the literal needs no expansion.
	/// </summary>
	internal string? ExpandedPattern { get; set; }

	/// <summary>Gets the text of the recorded <c>default</c> option, or <see langword="null"/>.</summary>
	internal string? Default { get; init; }

	/// <summary>Gets the column of the opening backtick of the pattern.</summary>
	internal required int PatternColumn { get; init; }

	/// <summary>Gets the zero-based position in declaration order.</summary>
	internal required int Index { get; init; }

	/// <summary>Gets a value indicating whether the <c>carry</c> option was recorded.</summary>
	internal bool IsCarry { get; init; }

	/// <summary>Gets a value indicating whether the <c>backfill</c> option was recorded.</summary>
	internal bool IsBackfill { get; init; }

	/// <summary>Gets a value indicating whether the <c>collect</c> option was recorded.</summary>
	internal bool IsCollect { get; init; }

	/// <summary>Gets a value indicating whether the <c>required</c> option was recorded.</summary>
	internal bool IsRequired { get; init; }

	/// <summary>Gets a value indicating whether the <c>key</c> option was recorded.</summary>
	internal bool IsKey { get; init; }

	/// <summary>Gets the text of the recorded <c>placeholder</c> option, or <see langword="null"/>.</summary>
	internal string? Placeholder { get; init; }

	/// <summary>Gets the type named by the recorded <c>as</c> option, or <see cref="FieldType.Text"/> when there is none.</summary>
	internal FieldType Type { get; init; }

	/// <summary>
	/// Gets or sets a value indicating whether the pattern of the field is bad (empty, too long, or refused by a check), so
	/// that rules which use the field are scanned but not expanded.
	/// </summary>
	internal bool IsPatternRejected { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether a rule that was scanned references the field.
	/// </summary>
	internal bool IsReferenced { get; set; }
}
