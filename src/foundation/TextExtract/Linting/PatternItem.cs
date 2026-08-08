// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// One element of a sequence of a regular-expression pattern as the linter models it: a character that is consumed, a group or a
/// zero-width assertion, with the number of times it may repeat.
/// </summary>
internal sealed class PatternItem
{
	/// <summary>
	/// Initializes an element.
	/// </summary>
	/// <param name="set">The characters that an element without a group consumes.</param>
	/// <param name="group">The content of a group, or <see langword="null"/> for a character, an assertion or a group that is not modelled.</param>
	/// <param name="isZeroWidth">Whether the element consumes nothing: an anchor, a look-around, a comment or an option, or an element that may repeat zero times at most.</param>
	/// <param name="isOpaque">Whether the element is an atomic group, which cannot be backtracked into and is not analysed inside.</param>
	/// <param name="min">The least number of repetitions.</param>
	/// <param name="max">The greatest number of repetitions; <c>-1</c> when there is no greatest number.</param>
	internal PatternItem(CharacterSet set, PatternAlternation? group, bool isZeroWidth, bool isOpaque, int min, int max)
	{
		Set = set;
		Group = group;
		IsZeroWidth = isZeroWidth;
		IsOpaque = isOpaque;
		Min = min;
		Max = max;
	}

	/// <summary>
	/// Gets the characters that an element without a group consumes.
	/// </summary>
	internal CharacterSet Set { get; }

	/// <summary>
	/// Gets the content of a group; <see langword="null"/> for an element that is not a group.
	/// </summary>
	internal PatternAlternation? Group { get; }

	/// <summary>
	/// Gets a value that tells whether the element consumes nothing.
	/// </summary>
	internal bool IsZeroWidth { get; }

	/// <summary>
	/// Gets a value that tells whether the element is an atomic group.
	/// </summary>
	internal bool IsOpaque { get; }

	/// <summary>
	/// Gets the least number of repetitions.
	/// </summary>
	internal int Min { get; }

	/// <summary>
	/// Gets the greatest number of repetitions; <c>-1</c> when there is none.
	/// </summary>
	internal int Max { get; }

	/// <summary>
	/// Gets a value that tells whether the element repeats without a greatest number.
	/// </summary>
	internal bool IsUnbounded => Max < 0;

	/// <summary>
	/// Gets the characters that can start a match of the element.
	/// </summary>
	internal CharacterSet First => IsZeroWidth ? CharacterSet.Empty : Group?.First ?? Set;

	/// <summary>
	/// Gets a value that tells whether the element can match the empty text.
	/// </summary>
	internal bool IsNullable => IsZeroWidth || Min == 0 || (Group?.IsNullable ?? false);
}
