// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Splits one line of a template into tokens, left to right, one character at a time.
/// </summary>
/// <remarks>
/// <para>
/// The lexer is hand-written and uses no regular expression. It stops at the first character that is invalid where it
/// stands and reports exactly one lexical error for the line; the caller drops such a line. The code of the error
/// depends on the character, in the order the characters are met: a character that cannot be part of any token
/// (TX0004), a control character other than tab inside a literal (TX0005) and, in a string, a backslash that is not
/// followed by a double quote or a backslash (TX0008). A line that ends inside a literal is discovered last: TX0006
/// for a pattern and TX0007 for a string, positioned at the opening delimiter.
/// </para>
/// </remarks>
internal static class LineLexer
{
	/// <summary>
	/// Splits a line into tokens.
	/// </summary>
	/// <param name="line">The line without its terminator and without a leading byte-order mark.</param>
	/// <param name="lineNumber">The 1-based number of the line, used for the position of an error.</param>
	/// <param name="dotIsWordCharacter">Whether a full stop is a word character, as it is in a catalog.</param>
	/// <param name="tokens">Receives the tokens in order; the list is not cleared.</param>
	/// <param name="error">Receives the lexical error when the method returns <see langword="false"/>.</param>
	/// <returns><see langword="true"/> when the whole line was split; <see langword="false"/> when it holds a lexical error.</returns>
	internal static bool TryTokenize(string line, int lineNumber, bool dotIsWordCharacter, List<Token> tokens, out Diagnostic error)
	{
		int i = 0;
		while (i < line.Length)
		{
			char c = line[i];
			if (c is ' ' or '\t')
			{
				i++;
			}
			else if (c == '#')
			{
				break;
			}
			else if (c == ',')
			{
				tokens.Add(new Token(TokenKind.Comma, i + 1, 1, ","));
				i++;
			}
			else if (IsWordCharacter(c, dotIsWordCharacter))
			{
				int start = i;
				while (i < line.Length && IsWordCharacter(line[i], dotIsWordCharacter))
				{
					i++;
				}

				tokens.Add(new Token(TokenKind.Word, start + 1, i - start, line.Substring(start, i - start)));
			}
			else if (c == '`')
			{
				if (!TryReadPattern(line, lineNumber, ref i, tokens, out error))
				{
					return false;
				}
			}
			else if (c == '"')
			{
				if (!TryReadString(line, lineNumber, ref i, tokens, out error))
				{
					return false;
				}
			}
			else
			{
				error = CreateInvalidCharacter(line, lineNumber, i);
				return false;
			}
		}

		error = default;
		return true;
	}

	private static bool IsWordCharacter(char c, bool dotIsWordCharacter) =>
		char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-' || (dotIsWordCharacter && c == '.');

	private static bool TryReadPattern(string line, int lineNumber, ref int index, List<Token> tokens, out Diagnostic error)
	{
		int start = index;
		int i = index + 1;
		StringBuilder? decoded = null;
		int segmentStart = i;
		while (true)
		{
			if (i >= line.Length)
			{
				error = DiagnosticFactory.UnterminatedPattern(lineNumber, start + 1);
				return false;
			}

			char c = line[i];
			if (c == '`')
			{
				if (i + 1 < line.Length && line[i + 1] == '`')
				{
					decoded ??= new StringBuilder();
					_ = decoded.Append(line, segmentStart, i - segmentStart + 1);
					i += 2;
					segmentStart = i;
					continue;
				}

				break;
			}

			if (char.IsControl(c) && c != '\t')
			{
				error = DiagnosticFactory.ControlCharacter(lineNumber, i + 1, c);
				return false;
			}

			i++;
		}

		string text = decoded is null
			? line.Substring(segmentStart, i - segmentStart)
			: decoded.Append(line, segmentStart, i - segmentStart).ToString();
		i++;
		tokens.Add(new Token(TokenKind.Pattern, start + 1, i - start, text));
		index = i;
		error = default;
		return true;
	}

	private static bool TryReadString(string line, int lineNumber, ref int index, List<Token> tokens, out Diagnostic error)
	{
		int start = index;
		int i = index + 1;
		StringBuilder decoded = new();
		while (true)
		{
			if (i >= line.Length)
			{
				error = DiagnosticFactory.UnterminatedString(lineNumber, start + 1);
				return false;
			}

			char c = line[i];
			if (c == '"')
			{
				break;
			}

			if (c == '\\')
			{
				if (i + 1 < line.Length && line[i + 1] is '"' or '\\')
				{
					_ = decoded.Append(line[i + 1]);
					i += 2;
					continue;
				}

				error = DiagnosticFactory.InvalidStringEscape(lineNumber, i + 1);
				return false;
			}

			if (char.IsControl(c) && c != '\t')
			{
				error = DiagnosticFactory.ControlCharacter(lineNumber, i + 1, c);
				return false;
			}

			_ = decoded.Append(c);
			i++;
		}

		i++;
		tokens.Add(new Token(TokenKind.String, start + 1, i - start, decoded.ToString()));
		index = i;
		error = default;
		return true;
	}

	private static Diagnostic CreateInvalidCharacter(string line, int lineNumber, int index)
	{
		char c = line[index];
		if (char.IsHighSurrogate(c) && index + 1 < line.Length && char.IsLowSurrogate(line[index + 1]))
		{
			string pair = line.Substring(index, 2);
			return DiagnosticFactory.InvalidCharacter(lineNumber, index + 1, pair, char.ConvertToUtf32(c, line[index + 1]));
		}

		string shown = char.IsControl(c) || char.IsSurrogate(c) ? "?" : new string(c, 1);
		return DiagnosticFactory.InvalidCharacter(lineNumber, index + 1, shown, c);
	}
}
