// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// The few facts about regular-expression text that the reference scan and the construct scan share.
/// </summary>
internal static class PatternSyntax
{
	/// <summary>
	/// Finds the end of a character class that opens at a position.
	/// </summary>
	/// <param name="text">The pattern text.</param>
	/// <param name="openIndex">The position of the opening <c>[</c>.</param>
	/// <returns>
	/// The position just after the closing <c>]</c>, or the length of the text when the class is not closed.
	/// </returns>
	/// <remarks>
	/// The scan is a single loop with one flag that says whether the next member is the first one. Right after the opening
	/// bracket an optional <c>^</c> negates the class and the first member still follows it; a <c>]</c> in the first
	/// position is an ordinary member, any later <c>]</c> closes the class. A backslash escapes the character after it,
	/// whatever that character is.
	/// </remarks>
	internal static int SkipCharacterClass(string text, int openIndex)
	{
		int negationIndex = openIndex + 1;
		int i = negationIndex;
		bool atFirstMember = true;
		while (i < text.Length)
		{
			char c = text[i];
			if (c == '^' && i == negationIndex)
			{
				// Negation is not a member, so the first member is still to come.
				i++;
				continue;
			}

			if (c == ']' && !atFirstMember)
			{
				return i + 1;
			}

			i += c == '\\' ? 2 : 1;
			atFirstMember = false;
		}

		return text.Length;
	}
}
