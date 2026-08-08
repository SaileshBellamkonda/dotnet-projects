// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Model;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// A match line that the reader accepted: its literal, its actions and the positions that later checks report at.
/// </summary>
internal sealed class RuleDeclaration
{
	/// <summary>Gets the state the rule belongs to.</summary>
	internal required StateDeclaration State { get; init; }

	/// <summary>Gets the 1-based line of the rule.</summary>
	internal required int Line { get; init; }

	/// <summary>Gets the decoded text of the pattern literal.</summary>
	internal required string Literal { get; init; }

	/// <summary>Gets the column of the opening backtick of the literal.</summary>
	internal required int LiteralColumn { get; init; }

	/// <summary>Gets a value indicating whether the literal is over the pattern limit and so is neither scanned nor compiled.</summary>
	internal required bool IsOversize { get; init; }

	/// <summary>Gets the record action.</summary>
	internal RecordAction RecordAction { get; init; }

	/// <summary>Gets the flow action.</summary>
	internal FlowAction FlowAction { get; init; }

	/// <summary>Gets the name of the <c>goto</c> target, or <see langword="null"/>.</summary>
	internal string? GotoTarget { get; init; }

	/// <summary>Gets the column of the <c>goto</c> target name.</summary>
	internal int GotoColumn { get; init; }

	/// <summary>Gets the text of the <c>abort</c> action, or <see langword="null"/>.</summary>
	internal string? AbortText { get; init; }
}
