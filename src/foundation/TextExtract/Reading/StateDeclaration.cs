// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// A state line, accepted or rejected, that the reader met.
/// </summary>
/// <remarks>
/// A rejected state still opens a group of rules that are read and checked like any others, but it cannot be a
/// <c>goto</c> target, is never the initial state and does not count for the state limit.
/// </remarks>
internal sealed class StateDeclaration
{
	/// <summary>Gets the name as written; the empty text when the line had no name.</summary>
	internal required string Name { get; init; }

	/// <summary>Gets the 1-based line of the declaration.</summary>
	internal required int Line { get; init; }

	/// <summary>Gets the column of the name, or of the keyword when the line had no name.</summary>
	internal required int NameColumn { get; init; }

	/// <summary>Gets a value indicating whether the state was accepted.</summary>
	internal required bool IsAccepted { get; init; }

	/// <summary>Gets the zero-based position among the accepted states, or <c>-1</c> for a rejected state.</summary>
	internal required int Index { get; init; }

	/// <summary>Gets or sets the number of rules that were accepted in the state.</summary>
	internal int RuleCount { get; set; }

	/// <summary>Gets or sets a value indicating whether an accepted rule goes to the state.</summary>
	internal bool IsTargeted { get; set; }
}
