// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Reads C# source text for the tests that scan sources.
/// </summary>
internal static class CodeText
{
	/// <summary>Removes the comments from C# source and leaves everything else, strings and characters included, as it is.</summary>
	/// <param name="source">The source text.</param>
	/// <returns>The source without its line comments and block comments (a block comment leaves one space). Comment marks inside a string, verbatim, interpolated, raw or character literal are not comments; those in a hole of an interpolated string are.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
	internal static string StripComments(string source)
	{
		ArgumentNullException.ThrowIfNull(source);

		StringBuilder code = new(source.Length);
		_ = CopyCode(source, 0, code, inHole: false);
		return code.ToString();
	}

	// Copies code from the index and drops the comments. In a hole of an interpolated string it stops at the brace that closes the hole, or at the colon that starts its format, and returns that index; otherwise it runs to the end.
	private static int CopyCode(string source, int index, StringBuilder code, bool inHole)
	{
		int depth = 0;
		while (index < source.Length)
		{
			char current = source[index];
			char next = index + 1 < source.Length ? source[index + 1] : '\0';
			if (current == '/' && next == '/')
			{
				while (index < source.Length && source[index] is not ('\r' or '\n'))
				{
					index++;
				}
			}
			else if (current == '/' && next == '*')
			{
				int end = source.IndexOf("*/", index + 2, StringComparison.Ordinal);
				index = end < 0 ? source.Length : end + 2;
				_ = code.Append(' ');
			}
			else if (current == '"')
			{
				index = CopyString(source, index, code);
			}
			else if (current == '\'')
			{
				index = CopyCharacter(source, index, code);
			}
			else if (inHole && depth == 0 && (current == '}' || (current == ':' && next != ':' && source[index - 1] != ':')))
			{
				return index;
			}
			else
			{
				if (current is '{' or '(' or '[')
				{
					depth++;
				}
				else if (current is '}' or ')' or ']')
				{
					depth--;
				}

				_ = code.Append(current);
				index++;
			}
		}

		return index;
	}

	// Copies a string literal that starts at the quote at the index and returns the index after it. A raw string ends at as many quotes as it started with, a verbatim string at a quote that is not doubled, any other string at a quote that is not escaped.
	private static int CopyString(string source, int start, StringBuilder code)
	{
		int dollars = 0;
		bool verbatim = false;
		for (int back = start - 1; back >= 0 && source[back] is '$' or '@'; back--)
		{
			if (source[back] == '$')
			{
				dollars++;
			}
			else
			{
				verbatim = true;
			}
		}

		int quotes = Run(source, start, '"');
		// A verbatim string can start with a doubled quote, so three quotes after an at sign are not a raw string.
		bool raw = !verbatim && quotes >= 3;
		int index = start + (raw ? quotes : 1);
		_ = code.Append(source, start, index - start);
		while (index < source.Length)
		{
			char current = source[index];
			char next = index + 1 < source.Length ? source[index + 1] : '\0';
			if (current == '"' && raw)
			{
				int run = Run(source, index, '"');
				_ = code.Append(source, index, run);
				index += run;
				if (run >= quotes)
				{
					return index;
				}
			}
			else if (current == '{' && dollars > 0 && raw)
			{
				// As many braces as there are dollars open a hole; fewer are text.
				int run = Run(source, index, '{');
				_ = code.Append(source, index, run);
				index += run;
				if (run >= dollars)
				{
					index = CopyCode(source, index, code, inHole: true);
				}
			}
			else if ((current == '\\' && !raw && !verbatim) || (current == '"' && verbatim && next == '"') || (current == '{' && dollars > 0 && next == '{'))
			{
				int length = Math.Min(2, source.Length - index);
				_ = code.Append(source, index, length);
				index += length;
			}
			else if (current == '"')
			{
				_ = code.Append(current);
				return index + 1;
			}
			else if (current == '{' && dollars > 0)
			{
				_ = code.Append(current);
				index = CopyCode(source, index + 1, code, inHole: true);
			}
			else if (current is '\r' or '\n' && !raw && !verbatim)
			{
				// An ordinary string cannot span lines: what looked like one was a quote in a directive.
				return index;
			}
			else
			{
				_ = code.Append(current);
				index++;
			}
		}

		return index;
	}

	// Copies a character literal and returns the index after it; it ends at the line at the latest, so that an apostrophe in a directive does not swallow the file.
	private static int CopyCharacter(string source, int start, StringBuilder code)
	{
		int index = start + 1;
		while (index < source.Length && source[index] is not ('\'' or '\r' or '\n'))
		{
			index += source[index] == '\\' ? 2 : 1;
		}

		index = Math.Min(index < source.Length && source[index] == '\'' ? index + 1 : index, source.Length);
		_ = code.Append(source, start, index - start);
		return index;
	}

	private static int Run(string source, int start, char value)
	{
		int length = 0;
		while (start + length < source.Length && source[start + length] == value)
		{
			length++;
		}

		return length;
	}
}
