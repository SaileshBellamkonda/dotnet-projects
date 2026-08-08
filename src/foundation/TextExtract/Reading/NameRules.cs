// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// The rules for the names of fields and states.
/// </summary>
internal static class NameRules
{
	/// <summary>
	/// Determines whether a word is a valid field name: <c>[A-Za-z_][A-Za-z0-9_]*</c> within the length limit.
	/// </summary>
	/// <param name="name">The word to test.</param>
	/// <param name="maxChars">The longest valid name.</param>
	/// <returns><see langword="true"/> when the name is valid.</returns>
	internal static bool IsValidFieldName(string name, int maxChars)
	{
		if (name.Length == 0 || name.Length > maxChars)
		{
			return false;
		}

		if (!(char.IsAsciiLetter(name[0]) || name[0] == '_'))
		{
			return false;
		}

		for (int i = 1; i < name.Length; i++)
		{
			if (!IsNameCharacter(name[i]))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Determines whether a word is a valid state name: <c>[A-Za-z0-9_]+</c> within the length limit.
	/// </summary>
	/// <param name="name">The word to test.</param>
	/// <param name="maxChars">The longest valid name.</param>
	/// <returns><see langword="true"/> when the name is valid.</returns>
	internal static bool IsValidStateName(string name, int maxChars)
	{
		if (name.Length == 0 || name.Length > maxChars)
		{
			return false;
		}

		foreach (char c in name)
		{
			if (!IsNameCharacter(c))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// The largest number of characters of a template name.
	/// </summary>
	internal const int MAX_TEMPLATE_NAME_CHARS = 128;

	/// <summary>
	/// Determines whether a word is a valid template name: a letter, a digit or an underscore followed by letters, digits,
	/// underscores, hyphens and full stops, at most 128 characters.
	/// </summary>
	/// <param name="name">The text to test.</param>
	/// <returns><see langword="true"/> when the name is valid.</returns>
	internal static bool IsValidTemplateName(string name)
	{
		if (name.Length == 0 || name.Length > MAX_TEMPLATE_NAME_CHARS)
		{
			return false;
		}

		if (!(char.IsAsciiLetterOrDigit(name[0]) || name[0] == '_'))
		{
			return false;
		}

		for (int i = 1; i < name.Length; i++)
		{
			char c = name[i];
			if (!(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Determines whether a character may appear in a name or in a field reference: a letter, a digit or an underscore.
	/// </summary>
	/// <param name="c">The character to test.</param>
	/// <returns><see langword="true"/> for an ASCII letter, an ASCII digit or an underscore.</returns>
	internal static bool IsNameCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';
}
