// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>Makes text that a server had a say in safe to print.</summary>
internal static class ServerText
{
	/// <summary>Escapes what could move the cursor, hide or reorder text, or start a line.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text on one line, with a backslash doubled and every such character as an escape.</returns>
	public static string Escape(string text)
	{
		StringBuilder safe = new(text.Length);

		foreach (char character in text)
		{
			switch (character)
			{
				case '\\':
					safe.Append(@"\\");
					break;
				case '\r':
					safe.Append(@"\r");
					break;
				case '\n':
					safe.Append(@"\n");
					break;
				case '\t':
					safe.Append(@"\t");
					break;
				default:
					if (char.GetUnicodeCategory(character) is UnicodeCategory.Control
						or UnicodeCategory.Format
						or UnicodeCategory.LineSeparator
						or UnicodeCategory.ParagraphSeparator)
					{
						safe.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:x4}");
					}
					else
					{
						safe.Append(character);
					}

					break;
			}
		}

		return safe.ToString();
	}
}
