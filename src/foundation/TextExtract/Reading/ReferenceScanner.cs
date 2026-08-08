// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Finds the field references <c>{{NAME}}</c> and, from format version 3, the fragment references <c>{{@NAME}}</c> in the text of a
/// pattern literal.
/// </summary>
/// <remarks>
/// <para>
/// The scan runs left to right. A backslash and the character after it form an escape pair and are skipped. Outside a
/// character class, a <c>[</c> opens a class whose content is skipped, so that <c>{{</c> is an ordinary pair of
/// characters there. Outside a class, <c>{{</c> starts a reference; it must read <c>{{NAME}}</c> exactly, or in format version 3
/// <c>{{@NAME}}</c>, with <c>NAME</c> a run of ASCII letters, digits and underscores that does not start with a digit, of any
/// length. Anything else is a malformed reference, after which the scan resumes just behind the opening braces.
/// </para>
/// </remarks>
internal static class ReferenceScanner
{
	/// <summary>
	/// Scans a pattern literal for references.
	/// </summary>
	/// <param name="text">The decoded text of the pattern literal.</param>
	/// <param name="formatVersion">The format version in force; from version 3 a reference may name a fragment.</param>
	/// <returns>The references and malformed double braces, in the order they appear.</returns>
	internal static List<ReferenceItem> Scan(string text, int formatVersion)
	{
		List<ReferenceItem> items = [];
		int i = 0;
		while (i < text.Length)
		{
			char c = text[i];
			if (c == '\\')
			{
				i += 2;
			}
			else if (c == '[')
			{
				i = PatternSyntax.SkipCharacterClass(text, i);
			}
			else if (c == '{' && i + 1 < text.Length && text[i + 1] == '{')
			{
				i = ScanReference(text, i, formatVersion, items);
			}
			else
			{
				i++;
			}
		}

		return items;
	}

	private static int ScanReference(string text, int start, int formatVersion, List<ReferenceItem> items)
	{
		int nameStart = start + 2;
		bool isFragment = formatVersion >= 3 && nameStart < text.Length && text[nameStart] == '@';
		if (isFragment)
		{
			nameStart++;
		}

		int nameEnd = nameStart;
		while (nameEnd < text.Length && NameRules.IsNameCharacter(text[nameEnd]))
		{
			nameEnd++;
		}

		bool wellFormed = nameEnd > nameStart
			&& !char.IsAsciiDigit(text[nameStart])
			&& nameEnd + 1 < text.Length
			&& text[nameEnd] == '}'
			&& text[nameEnd + 1] == '}';
		if (!wellFormed)
		{
			items.Add(new ReferenceItem(true, string.Empty, start, 2));
			return start + 2;
		}

		items.Add(new ReferenceItem(false, text.Substring(nameStart, nameEnd - nameStart), start, nameEnd + 2 - start, isFragment));
		return nameEnd + 2;
	}
}
