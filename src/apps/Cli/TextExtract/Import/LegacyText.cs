// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// The small text helpers of the importer: line splitting, blanks and words as the legacy format defines them.
/// </summary>
/// <remarks>
/// <para>
/// A <em>blank</em> is a space or a tab. A <em>word</em> is a non-empty run of ASCII letters, digits and underscores.
/// Nothing here depends on the culture or the environment.
/// </para>
/// </remarks>
internal static class LegacyText
{
	/// <summary>
	/// The byte-order mark that a legacy text may start with.
	/// </summary>
	internal const char BYTE_ORDER_MARK = '\uFEFF';

	/// <summary>
	/// Splits a legacy text into lines.
	/// </summary>
	/// <param name="text">The legacy text.</param>
	/// <returns>
	/// The lines without their terminators. A line ends at a line feed, a carriage return followed by a line feed, or a
	/// lone carriage return; a leading byte-order mark is dropped; a final terminator does not start another line.
	/// </returns>
	internal static List<string> SplitLines(string text)
	{
		List<string> lines = [];
		ReadOnlySpan<char> rest = text.AsSpan();
		if (rest.Length > 0 && rest[0] == BYTE_ORDER_MARK)
		{
			rest = rest[1..];
		}

		while (rest.Length > 0)
		{
			int end = rest.IndexOfAny('\r', '\n');
			if (end < 0)
			{
				lines.Add(rest.ToString());
				break;
			}

			lines.Add(rest[..end].ToString());
			int terminator = rest[end] == '\r' && end + 1 < rest.Length && rest[end + 1] == '\n' ? 2 : 1;
			rest = rest[(end + terminator)..];
		}

		return lines;
	}

	/// <summary>
	/// Determines whether a character is a blank.
	/// </summary>
	/// <param name="c">The character to test.</param>
	/// <returns><see langword="true"/> for a space or a tab.</returns>
	internal static bool IsBlank(char c) => c is ' ' or '\t';

	/// <summary>
	/// Determines whether a character is part of a word.
	/// </summary>
	/// <param name="c">The character to test.</param>
	/// <returns><see langword="true"/> for an ASCII letter, an ASCII digit or an underscore.</returns>
	internal static bool IsWordCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

	/// <summary>
	/// Determines whether a text is a word.
	/// </summary>
	/// <param name="text">The text to test.</param>
	/// <returns><see langword="true"/> when the text is not empty and holds only word characters.</returns>
	internal static bool IsWord(string text)
	{
		if (text.Length == 0)
		{
			return false;
		}

		foreach (char c in text)
		{
			if (!IsWordCharacter(c))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Determines whether a line is empty or holds only blanks.
	/// </summary>
	/// <param name="line">The line to test.</param>
	/// <returns><see langword="true"/> for a blank line.</returns>
	internal static bool IsBlankLine(string line) => FirstNonBlank(line) < 0;

	/// <summary>
	/// Finds the first character of a line that is not a blank.
	/// </summary>
	/// <param name="line">The line to search.</param>
	/// <returns>The index of the character, or <c>-1</c> when the line has none.</returns>
	internal static int FirstNonBlank(string line)
	{
		for (int i = 0; i < line.Length; i++)
		{
			if (!IsBlank(line[i]))
			{
				return i;
			}
		}

		return -1;
	}
}
