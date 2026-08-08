// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// The alternatives of a pattern or of one group: a pattern without a vertical bar has exactly one.
/// </summary>
internal sealed class PatternAlternation
{
	/// <summary>
	/// Initializes the alternation and works out which characters can start it.
	/// </summary>
	/// <param name="alternatives">The alternatives; there is at least one, and the array is not copied or changed.</param>
	internal PatternAlternation(PatternSequence[] alternatives)
	{
		Alternatives = alternatives;
		CharacterSet first = CharacterSet.Empty;
		bool nullable = false;
		foreach (PatternSequence alternative in alternatives)
		{
			first = first.Union(alternative.First);
			nullable |= alternative.IsNullable;
		}

		First = first;
		IsNullable = nullable;
	}

	/// <summary>
	/// Gets the alternatives in the order of the pattern.
	/// </summary>
	internal PatternSequence[] Alternatives { get; }

	/// <summary>
	/// Gets the characters that can start a non-empty match of some alternative.
	/// </summary>
	internal CharacterSet First { get; }

	/// <summary>
	/// Gets a value that tells whether some alternative can match the empty text.
	/// </summary>
	internal bool IsNullable { get; }
}
