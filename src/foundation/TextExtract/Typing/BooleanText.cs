// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Reads the Boolean words of the <c>bool</c> type.
/// </summary>
/// <remarks>
/// <para>
/// The words <c>true</c>, <c>yes</c>, <c>on</c> and <c>enabled</c> are true; <c>false</c>, <c>no</c>, <c>off</c> and
/// <c>disabled</c> are false. The letters are ASCII letters in either case; nothing else matches, no culture is consulted and the
/// text is never trimmed.
/// </para>
/// </remarks>
internal static class BooleanText
{
	/// <summary>
	/// The canonical text of a true value.
	/// </summary>
	internal const string TRUE_TEXT = "true";

	/// <summary>
	/// The canonical text of a false value.
	/// </summary>
	internal const string FALSE_TEXT = "false";

	/// <summary>
	/// Reads a Boolean word.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="value">Receives the value, or <see langword="false"/> when the text is not a Boolean word.</param>
	/// <returns><see langword="true"/> when the text is one of the eight words in any ASCII case.</returns>
	internal static bool TryParse(ReadOnlySpan<char> text, out bool value)
	{
		if (Matches(text, "true") || Matches(text, "yes") || Matches(text, "on") || Matches(text, "enabled"))
		{
			value = true;
			return true;
		}

		value = false;
		return Matches(text, "false") || Matches(text, "no") || Matches(text, "off") || Matches(text, "disabled");
	}

	/// <summary>
	/// Gets the canonical text of a Boolean value.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><c>true</c> or <c>false</c>.</returns>
	internal static string Format(bool value) => value ? TRUE_TEXT : FALSE_TEXT;

	/// <summary>
	/// Determines whether a text equals a lower-case word when the ASCII upper-case letters are folded to lower case.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="word">The word, in lower-case ASCII letters.</param>
	/// <returns><see langword="true"/> when the text has the length of the word and every character is the letter of the word or its ASCII upper-case form.</returns>
	private static bool Matches(ReadOnlySpan<char> text, string word)
	{
		if (text.Length != word.Length)
		{
			return false;
		}

		for (int i = 0; i < word.Length; i++)
		{
			// Setting bit 5 turns an ASCII upper-case letter into its lower-case form; a character above 0x7F stays above 0x7F.
			if ((text[i] | 0x20) != word[i])
			{
				return false;
			}
		}

		return true;
	}
}
