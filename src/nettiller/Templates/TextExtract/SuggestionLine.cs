// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// One line of a sample, with what the suggester needs to know about it.
/// </summary>
internal sealed class SuggestionLine
{
	/// <summary>What a line is, as far as the suggester can tell.</summary>
	internal enum LineKind
	{
		/// <summary>A line without a character other than white space.</summary>
		Blank,

		/// <summary>A line of dashes, equals signs or similar marks, as drawn under or around the header of a table.</summary>
		Separator,

		/// <summary>A line that holds a key, a separator sign and a value.</summary>
		KeyValue,

		/// <summary>Any other line.</summary>
		Other,
	}

	/// <summary>Gets the position of the line in the sample, counted from zero.</summary>
	internal required int Index { get; init; }

	/// <summary>Gets the kind of the line.</summary>
	internal required LineKind Kind { get; init; }

	/// <summary>Gets the text of the line without its terminator and without trailing white space.</summary>
	internal required string Text { get; init; }

	/// <summary>Gets the pieces of the line that white space separates.</summary>
	internal required IReadOnlyList<string> Tokens { get; init; }

	/// <summary>Gets the key of a <see cref="LineKind.KeyValue"/> line, with single spaces between its words; the empty text for any other line.</summary>
	internal string Key { get; init; } = string.Empty;

	/// <summary>Gets the sign that follows the key of a <see cref="LineKind.KeyValue"/> line.</summary>
	internal char Separator { get; init; }

	/// <summary>Gets the value of a <see cref="LineKind.KeyValue"/> line without white space around it; empty when the line has no value.</summary>
	internal string Value { get; init; } = string.Empty;
}
