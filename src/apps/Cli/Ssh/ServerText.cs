// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>Makes text that a server had a say in safe to print.</summary>
internal static class ServerText
{
	/// <summary>Escapes what could move the cursor, hide or reorder text, or start a line.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text on one line, with a backslash doubled and every such character as an escape.</returns>
	public static string Escape(string text) => Escape(text, backslashes: true);

	/// <summary>Escapes a message of this computer, whose paths keep their backslashes.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text on one line, every character <see cref="Escape(string)"/> names as an escape.</returns>
	public static string EscapeLocal(string text) => Escape(text, backslashes: false);

	private static string Escape(string text, bool backslashes)
	{
		StringBuilder safe = new(text.Length);

		for (int index = 0; index < text.Length;)
		{
			// A character above 16 bits is judged whole: its halves are surrogates, whatever it is.
			if (Rune.DecodeFromUtf16(text.AsSpan(index), out Rune rune, out int length) != OperationStatus.Done)
			{
				safe.Append(CultureInfo.InvariantCulture, $"\\u{(int)text[index]:x4}");
				index++;
				continue;
			}

			switch (rune.Value)
			{
				case '\\' when backslashes:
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
					if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control
						or UnicodeCategory.Format
						or UnicodeCategory.LineSeparator
						or UnicodeCategory.ParagraphSeparator
						or UnicodeCategory.OtherNotAssigned)
					{
						safe.Append(rune.IsBmp ? @"\u" : @"\U").Append(rune.Value.ToString(rune.IsBmp ? "x4" : "x8", CultureInfo.InvariantCulture));
					}
					else
					{
						safe.Append(text.AsSpan(index, length));
					}

					break;
			}

			index += length;
		}

		return safe.ToString();
	}
}
