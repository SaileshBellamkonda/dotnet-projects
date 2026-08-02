// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// Splits a JMESPath expression into tokens.
/// </summary>
internal static class Lexer
{
	/// <summary>
	/// Reads every token of an expression.
	/// </summary>
	/// <param name="expression">The expression text.</param>
	/// <param name="maxLength">The longest expression accepted.</param>
	/// <returns>The tokens; the last one is <see cref="TokenKind.End"/>.</returns>
	/// <exception cref="JmesPathException">Thrown when the expression is too long or holds text that is no token.</exception>
	public static List<Token> Tokenize(string expression, int maxLength)
	{
		if (expression.Length > maxLength)
		{
			throw JmesPathErrors.Limit(string.Create(
				CultureInfo.InvariantCulture,
				$"The expression is longer than {maxLength} characters."));
		}

		RequireWellFormed(expression);
		List<Token> tokens = [];
		int position = 0;
		while (position < expression.Length)
		{
			if (expression[position] is ' ' or '\t' or '\r' or '\n')
			{
				position++;
				continue;
			}

			tokens.Add(Read(expression, ref position));
		}

		tokens.Add(new(TokenKind.End, expression.Length, string.Empty));
		return tokens;
	}

	/// <summary>
	/// Refuses a surrogate without its pair, which is no text: in a string it could not be written as the result.
	/// </summary>
	private static void RequireWellFormed(string expression)
	{
		for (int index = 0; index < expression.Length; index++)
		{
			if (char.IsHighSurrogate(expression[index]) && index + 1 < expression.Length && char.IsLowSurrogate(expression[index + 1]))
			{
				index++;
			}
			else if (char.IsSurrogate(expression[index]))
			{
				throw JmesPathErrors.Syntax("The expression holds a surrogate without its pair.", index);
			}
		}
	}

	/// <summary>
	/// Reads the token that starts at the position and moves the position behind it.
	/// </summary>
	private static Token Read(string expression, ref int position)
	{
		int start = position;
		char first = expression[start];
		if (IsNameStart(first))
		{
			return new(TokenKind.Identifier, start, ReadName(expression, ref position));
		}

		if (char.IsAsciiDigit(first) || (first == '-' && char.IsAsciiDigit(Peek(expression, start + 1))))
		{
			position++;
			while (char.IsAsciiDigit(Peek(expression, position)))
			{
				position++;
			}

			return new(TokenKind.Number, start, expression[start..position]);
		}

		return first switch
		{
			'"' => ReadQuotedIdentifier(expression, ref position),
			'\'' => ReadRawString(expression, ref position),
			'`' => ReadLiteral(expression, ref position),
			'$' => ReadVariable(expression, ref position),
			_ => ReadOperator(expression, ref position),
		};
	}

	private static Token ReadOperator(string expression, ref int position)
	{
		int start = position;
		char first = expression[start];
		char second = Peek(expression, start + 1);
		(TokenKind kind, int length) = (first, second) switch
		{
			('&', '&') => (TokenKind.And, 2),
			('|', '|') => (TokenKind.Or, 2),
			('!', '=') => (TokenKind.NotEqual, 2),
			('=', '=') => (TokenKind.Equal, 2),
			('<', '=') => (TokenKind.LessOrEqual, 2),
			('>', '=') => (TokenKind.GreaterOrEqual, 2),
			('/', '/') => (TokenKind.IntegerDivide, 2),
			('[', '?') => (TokenKind.Filter, 2),
			('[', ']') => (TokenKind.Flatten, 2),
			('.', _) => (TokenKind.Dot, 1),
			(',', _) => (TokenKind.Comma, 1),
			(':', _) => (TokenKind.Colon, 1),
			('*', _) => (TokenKind.Star, 1),
			('@', _) => (TokenKind.Current, 1),
			('&', _) => (TokenKind.Ampersand, 1),
			('|', _) => (TokenKind.Pipe, 1),
			('!', _) => (TokenKind.Not, 1),
			('=', _) => (TokenKind.Assign, 1),
			('<', _) => (TokenKind.Less, 1),
			('>', _) => (TokenKind.Greater, 1),
			('+', _) => (TokenKind.Plus, 1),
			('-' or '−', _) => (TokenKind.Minus, 1),
			('×', _) => (TokenKind.Multiply, 1),
			('/' or '÷', _) => (TokenKind.Divide, 1),
			('%', _) => (TokenKind.Modulo, 1),
			('[', _) => (TokenKind.LeftBracket, 1),
			(']', _) => (TokenKind.RightBracket, 1),
			('{', _) => (TokenKind.LeftBrace, 1),
			('}', _) => (TokenKind.RightBrace, 1),
			('(', _) => (TokenKind.LeftParen, 1),
			(')', _) => (TokenKind.RightParen, 1),
			_ => throw JmesPathErrors.Syntax(
				string.Create(CultureInfo.InvariantCulture, $"Unexpected character U+{(int)first:X4}."),
				start),
		};

		position += length;
		return new(kind, start, string.Empty);
	}

	private static Token ReadVariable(string expression, ref int position)
	{
		int start = position;
		position++;
		return IsNameStart(Peek(expression, position))
			? new(TokenKind.Variable, start, ReadName(expression, ref position))
			: new(TokenKind.Root, start, string.Empty);
	}

	/// <summary>
	/// Reads a quoted identifier, which has the syntax of a JSON string that is not empty.
	/// </summary>
	private static Token ReadQuotedIdentifier(string expression, ref int position)
	{
		int start = position;
		position = FindClosing(expression, start) + 1;

		// The grammar asks for at least one character between the quotes.
		if (position - start == 2)
		{
			throw JmesPathErrors.Syntax("A quoted identifier must not be empty.", start);
		}

		try
		{
			using JsonDocument name = JsonDocument.Parse(expression.AsMemory(start, position - start));
			return new(TokenKind.QuotedIdentifier, start, name.RootElement.GetString()!);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// GetString throws InvalidOperationException for an escaped surrogate without its pair.
			throw JmesPathErrors.Syntax("The quoted identifier is not a JSON string.", start, exception);
		}
	}

	/// <summary>
	/// Reads a raw string, in which a backslash escapes only a quote and a backslash.
	/// </summary>
	private static Token ReadRawString(string expression, ref int position)
	{
		int start = position;
		int end = FindClosing(expression, start);
		position = end + 1;
		return new(TokenKind.RawString, start, Unescape(expression.AsSpan(start + 1, end - start - 1), '\'', true));
	}

	/// <summary>
	/// Reads a JSON literal, in which <c>\`</c> stands for a backtick and every other backslash belongs to the JSON text.
	/// </summary>
	private static Token ReadLiteral(string expression, ref int position)
	{
		int start = position;
		int end = FindClosing(expression, start);
		position = end + 1;
		return new(TokenKind.Literal, start, Unescape(expression.AsSpan(start + 1, end - start - 1), '`', false));
	}

	/// <summary>
	/// Gets the index of the character that closes the one at <paramref name="start"/>, skipping escaped characters.
	/// </summary>
	private static int FindClosing(string expression, int start)
	{
		char quote = expression[start];
		for (int index = start + 1; index < expression.Length; index++)
		{
			if (expression[index] == '\\')
			{
				index++;
			}
			else if (expression[index] == quote)
			{
				return index;
			}
		}

		throw JmesPathErrors.Syntax($"There is no closing {quote} character.", start);
	}

	private static string Unescape(ReadOnlySpan<char> text, char quote, bool escapesBackslash)
	{
		if (!text.Contains('\\'))
		{
			return text.ToString();
		}

		StringBuilder result = new(text.Length);
		for (int index = 0; index < text.Length; index++)
		{
			if (text[index] == '\\')
			{
				// FindClosing guarantees that a backslash has a following character.
				char next = text[++index];
				if (next != quote && !(escapesBackslash && next == '\\'))
				{
					result.Append('\\');
				}

				result.Append(next);
			}
			else
			{
				result.Append(text[index]);
			}
		}

		return result.ToString();
	}

	private static string ReadName(string expression, ref int position)
	{
		int start = position;
		while (IsNameStart(Peek(expression, position)) || char.IsAsciiDigit(Peek(expression, position)))
		{
			position++;
		}

		return expression[start..position];
	}

	private static bool IsNameStart(char character)
		=> char.IsAsciiLetter(character) || character == '_';

	private static char Peek(string expression, int index)
		=> index < expression.Length ? expression[index] : '\0';
}
