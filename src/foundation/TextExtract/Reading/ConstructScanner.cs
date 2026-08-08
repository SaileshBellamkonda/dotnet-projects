// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Finds the constructs that the non-backtracking regular-expression engine does not support.
/// </summary>
/// <remarks>
/// <para>
/// The constructs are look-ahead (<c>(?=</c>, <c>(?!</c>), look-behind (<c>(?&lt;=</c>, <c>(?&lt;!</c>), an atomic group
/// (<c>(?&gt;</c>), a conditional group (<c>(?(</c>) and <c>\G</c>. The scan respects backslash pairs and character
/// classes as the reference scan does. It does not recognize regular-expression comments, so a construct written inside a
/// comment group is found as well; the rule is then left without a screen although the platform could have built one.
/// </para>
/// </remarks>
internal static class ConstructScanner
{
	/// <summary>
	/// Determines whether an expanded pattern contains a construct that the non-backtracking engine does not support.
	/// </summary>
	/// <param name="pattern">The expanded pattern, without the anchor wrapper.</param>
	/// <returns><see langword="true"/> when such a construct is present.</returns>
	internal static bool ContainsUnsupportedConstruct(string pattern)
	{
		int i = 0;
		while (i < pattern.Length)
		{
			char c = pattern[i];
			if (c == '\\')
			{
				if (i + 1 < pattern.Length && pattern[i + 1] == 'G')
				{
					return true;
				}

				i += 2;
			}
			else if (c == '[')
			{
				i = PatternSyntax.SkipCharacterClass(pattern, i);
			}
			else if (c == '(' && IsUnsupportedGroupStart(pattern, i))
			{
				return true;
			}
			else
			{
				i++;
			}
		}

		return false;
	}

	private static bool IsUnsupportedGroupStart(string pattern, int openIndex)
	{
		if (openIndex + 2 >= pattern.Length || pattern[openIndex + 1] != '?')
		{
			return false;
		}

		char kind = pattern[openIndex + 2];
		if (kind is '=' or '!' or '>' or '(')
		{
			return true;
		}

		return kind == '<' && openIndex + 3 < pattern.Length && pattern[openIndex + 3] is '=' or '!';
	}
}
