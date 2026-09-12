// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Writes text of the sample as the text of a pattern literal of a template.
/// </summary>
/// <remarks>
/// <para>
/// A pattern literal is a regular expression between backticks. Text that came from a sample is written so that it matches itself: the characters that a regular expression reads as syntax get a backslash,
/// a backtick is doubled as the template syntax asks, and a control character, which a pattern literal may not hold, is written as a <c>\uXXXX</c> escape.
/// </para>
/// </remarks>
internal static class SuggestionPatterns
{
	private const string SYNTAX_CHARACTERS = @"\*+?|{}[]()^$.#";

	/// <summary>The pattern of a field that holds the last cell of a row of a table with columns at fixed positions: the rest of the line, from its first character to its last one that is not white space.</summary>
	internal const string LAST_CELL = @"\S(?:.*\S)?";

	/// <summary>Writes a piece of text so that a pattern matches exactly that text.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text as part of a pattern literal.</returns>
	internal static string Escape(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		StringBuilder pattern = new();
		foreach (char character in text)
		{
			if (character == '`')
			{
				pattern.Append("``");
			}
			else if (char.IsControl(character))
			{
				pattern.Append(@"\u").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
			}
			else
			{
				if (SYNTAX_CHARACTERS.Contains(character, StringComparison.Ordinal))
				{
					pattern.Append('\\');
				}

				pattern.Append(character);
			}
		}

		return pattern.ToString();
	}

	/// <summary>Writes words as a pattern that matches them in order with white space between them.</summary>
	/// <param name="words">The words.</param>
	/// <returns>The pattern.</returns>
	internal static string Words(IEnumerable<string> words)
	{
		ArgumentNullException.ThrowIfNull(words);

		return string.Join(@"\s+", words.Select(Escape));
	}

	/// <summary>Writes the pattern of a field that holds a cell of at most so many characters: text that starts and ends with a character that is not white space and may hold white space between.</summary>
	/// <param name="maxChars">The greatest number of characters of a cell, at least one.</param>
	/// <returns>The pattern.</returns>
	internal static string Cell(int maxChars) => maxChars switch
	{
		<= 1 => @"\S",
		2 => @"\S\S?",
		_ => @"\S(?:.{0," + (maxChars - 2).ToString(CultureInfo.InvariantCulture) + @"}\S)?",
	};

	/// <summary>Writes the pattern of a row of a table whose columns start at fixed positions.</summary>
	/// <param name="names">The names of the fields, one for each column.</param>
	/// <param name="starts">The position at which each column after the first one starts, in order; one fewer than the names.</param>
	/// <returns>The pattern.</returns>
	/// <remarks>
	/// <para>
	/// A look-behind pins the start of each column: the text before it is exactly as long as the position of the column, so a cell of several words stays in its column and a column without a value stays empty. The line must reach the
	/// second column; after it the line may end early, which leaves the remaining cells empty. A pattern with a look-behind runs on the backtracking engine, which the reader reports as information.
	/// </para>
	/// </remarks>
	internal static string PositionRow(IReadOnlyList<string> names, IReadOnlyList<int> starts)
	{
		ArgumentNullException.ThrowIfNull(names);
		ArgumentNullException.ThrowIfNull(starts);

		StringBuilder pattern = new(@"\s*");
		for (int column = 0; column < names.Count; column++)
		{
			if (column == 1)
			{
				pattern.Append(@" *(?<=^.{").Append(starts[0].ToString(CultureInfo.InvariantCulture)).Append("})");
			}
			else if (column > 1)
			{
				pattern.Append(@"(?: *(?<=^.{").Append(starts[column - 1].ToString(CultureInfo.InvariantCulture)).Append(@"})| *$)");
			}

			pattern.Append("{{").Append(names[column]).Append("}}?");
		}

		return pattern.Append(@"\s*$").ToString();
	}

	/// <summary>Writes a pattern for a line that holds only the given marks and white space.</summary>
	/// <param name="marks">The marks that the separator lines of the sample are drawn with.</param>
	/// <returns>The pattern.</returns>
	internal static string MarkLine(IEnumerable<char> marks)
	{
		ArgumentNullException.ThrowIfNull(marks);

		string members = string.Concat(marks.Select(static mark => mark == '-' ? @"\-" : mark.ToString()));
		return @"\s*[" + members + @"][" + members + @"\s]*$";
	}
}
