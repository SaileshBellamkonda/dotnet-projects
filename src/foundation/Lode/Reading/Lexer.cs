// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Splits the UTF-8 bytes of a document into tokens, checking the encoding and the limits as it goes.
/// </summary>
/// <remarks>
/// <para>
/// The first error is added to the diagnostics and every later call returns <see cref="TokenKind.Error"/>. The lexer
/// makes no string until <see cref="GetText"/> is called, so a caller can check the length of a key first. Every loop
/// advances through the input, and comment nesting is counted, not followed by calls.
/// </para>
/// </remarks>
internal ref partial struct Lexer
{
	/// <summary>The bytes from which an excerpt is made; more than 80 code units can take.</summary>
	private const int EXCERPT_BYTES = 400;

	private readonly ReadOnlySpan<byte> _input;
	private readonly LodeLimits _limits;
	private readonly DiagnosticBag _diagnostics;
	private int _offset;
	private int _line;
	private int _column;
	private bool _failed;
	private int _documentationStart;
	private int _documentationEnd;

	/// <summary>Initializes a lexer at the start of a document.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="limits">The limits of the read.</param>
	/// <param name="diagnostics">Receives errors and warnings.</param>
	public Lexer(ReadOnlySpan<byte> utf8, LodeLimits limits, DiagnosticBag diagnostics)
	{
		_input = utf8;
		_limits = limits;
		_diagnostics = diagnostics;
		_line = 1;
		_column = 1;
	}

	/// <summary>Gets the bytes of the document.</summary>
	/// <value>All of them.</value>
	public readonly ReadOnlySpan<byte> Input => _input;

	/// <summary>Gets a value indicating whether a <c>t"</c> is a token of its own.</summary>
	/// <value>Set for a reader of the full profile, which then reads the parts with <see cref="ReadTemplatePart"/>.</value>
	public bool SplitTemplates { get; init; }

	/// <summary>Gets the position of the next byte to read.</summary>
	/// <value>After the last token or word.</value>
	public readonly TextPosition Position => new(_line, _column, _offset);

	/// <summary>Takes the <c>%</c> of a directive token alone, as the remainder operator.</summary>
	/// <param name="directive">The token that was read last.</param>
	/// <returns>The operator; the next token starts right after it.</returns>
	public Token SplitRemainder(Token directive)
	{
		_offset = directive.Start.Offset + 1;
		_column = directive.Start.Column + 1;
		return directive with { Kind = TokenKind.Operator, ByteLength = 1, End = _offset };
	}

	/// <summary>Reads the next token.</summary>
	/// <returns>The token; <see cref="TokenKind.EndOfInput"/> at the end and <see cref="TokenKind.Error"/> after an error.</returns>
	public Token Next()
	{
		int before = _offset;
		bool lineBreak = false;
		_documentationStart = -1;
		if (_failed)
		{
			return ErrorToken();
		}

		if (_offset == 0 && _input.StartsWith("\uFEFF"u8))
		{
			Fail(DiagnosticCodes.GBLD0002, Position);
			return ErrorToken();
		}

		if (!SkipTrivia(ref lineBreak))
		{
			return ErrorToken();
		}

		Token token = new(TokenKind.EndOfInput, Position, _offset, _offset > before, lineBreak);
		if (_documentationStart >= 0)
		{
			token = token with { DocumentationStart = _documentationStart, DocumentationLength = _documentationEnd - _documentationStart };
		}

		if (_offset == _input.Length)
		{
			return token;
		}

		bool read = ReadToken(ref token);
		return read ? token with { End = _offset } : token with { Kind = TokenKind.Error, End = _offset };
	}

	private readonly Token ErrorToken()
		=> new(TokenKind.Error, Position, _offset, false, false);

	private readonly byte Peek(int ahead)
		=> _offset + ahead < _input.Length ? _input[_offset + ahead] : (byte)0;

	private void Advance(int count)
	{
		_offset += count;
		_column += count;
	}

	private bool ReadToken(ref Token token)
	{
		byte first = Peek(0);
		byte second = Peek(1);
		if (char.IsAsciiDigit((char)first) || (first is (byte)'+' or (byte)'-' && char.IsAsciiDigit((char)second)))
		{
			return ReadLiteral(ref token);
		}

		if (char.IsAsciiLetter((char)first) || first == '_')
		{
			return ReadWord(ref token);
		}

		switch (first)
		{
			case (byte)'"':
				return second == '"' && Peek(2) == '"' ? ReadMultilineString(ref token) : ReadQuotedString(ref token, TokenKind.QuotedString);
			case (byte)'/' when second == '-':
				return Punctuation(ref token, TokenKind.Removal, 2);
			case (byte)'%' when char.IsAsciiLetter((char)second):
				{
					Advance(1);
					int length = IdentifierLength();
					Advance(length);
					token = token with { Kind = TokenKind.Directive, ByteLength = length };
					return true;
				}

			case (byte)'.' when second == '.':
				return Punctuation(ref token, TokenKind.Operator, Peek(2) == '.' ? 3 : 2);
			default:
				break;
		}

		TokenKind kind = first switch
		{
			(byte)'{' => TokenKind.LeftBrace,
			(byte)'}' => TokenKind.RightBrace,
			(byte)'[' => TokenKind.LeftBracket,
			(byte)']' => TokenKind.RightBracket,
			(byte)'(' => TokenKind.LeftParenthesis,
			(byte)')' => TokenKind.RightParenthesis,
			(byte)':' => TokenKind.Colon,
			(byte)',' => TokenKind.Comma,
			(byte)';' => TokenKind.Semicolon,
			(byte)'.' => TokenKind.Dot,
			(byte)'@' => TokenKind.At,
			(byte)'+' or (byte)'-' or (byte)'*' or (byte)'/' or (byte)'%' or (byte)'=' or (byte)'!' or (byte)'<' or (byte)'>'
				or (byte)'?' or (byte)'|' or (byte)'&' or (byte)'$' => TokenKind.Operator,
			_ => TokenKind.Error,
		};

		if (kind == TokenKind.Error)
		{
			return Unexpected();
		}

		bool pair = kind == TokenKind.Operator
			&& ((second == '=' && first is (byte)'=' or (byte)'!' or (byte)'<' or (byte)'>')
				|| (first == '=' && second == '~')
				|| (second == first && first is (byte)'&' or (byte)'|' or (byte)'?'));
		return Punctuation(ref token, kind, pair ? 2 : 1);
	}

	private bool Punctuation(ref Token token, TokenKind kind, int length)
	{
		Advance(length);
		token = token with { Kind = kind };
		return true;
	}

	private readonly int IdentifierLength()
	{
		int length = 0;
		while (IsIdentifierByte(Peek(length)))
		{
			length++;
		}

		return length;
	}

	private static bool IsIdentifierByte(byte value)
		=> char.IsAsciiLetterOrDigit((char)value) || value is (byte)'_' or (byte)'-';

	// An identifier, or a string with a prefix that is glued to it.
	private bool ReadWord(ref Token token)
	{
		int length = IdentifierLength();
		byte prefix = length == 1 ? Peek(0) : (byte)0;
		if (prefix == 'r' && Peek(1) == '#')
		{
			int hashes = 1;
			while (Peek(1 + hashes) == '#')
			{
				hashes++;
			}

			if (Peek(1 + hashes) == '"')
			{
				return ReadRawString(ref token, hashes);
			}
		}

		if (Peek(1) == '"' && prefix is (byte)'b' or (byte)'x')
		{
			return ReadBytes(ref token, prefix == 'x');
		}

		if (Peek(1) == '"' && prefix == 't')
		{
			Advance(1);
			if (SplitTemplates)
			{
				return Punctuation(ref token, TokenKind.TemplateString, 1);
			}

			return ReadQuotedString(ref token, TokenKind.TemplateString);
		}

		Advance(length);
		token = token with { Kind = TokenKind.Identifier, ByteLength = length };
		return true;
	}

	// A character that starts no token. A character the encoding rules refuse gets their code.
	private bool Unexpected()
	{
		TextPosition at = Position;
		if (!ConsumeCharacter(out Rune character, warn: false))
		{
			return false;
		}

		return Fail(DiagnosticCodes.GBLD0101, at, character.ToString());
	}

	private bool SkipTrivia(ref bool lineBreak)
	{
		while (_offset < _input.Length)
		{
			byte next = Peek(0);
			if (next is (byte)' ' or (byte)'\t')
			{
				Advance(1);
			}
			else if (next is (byte)'\n' or (byte)'\r')
			{
				if (!ConsumeLineEnding())
				{
					return false;
				}

				lineBreak = true;
			}
			else if (next == '/' && Peek(1) == '/')
			{
				bool documentation = Peek(2) == '/' && Peek(3) != '/';
				if (documentation && _documentationStart < 0)
				{
					_documentationStart = _offset;
				}

				while (_offset < _input.Length && Peek(0) is not ((byte)'\n' or (byte)'\r'))
				{
					if (!ConsumeCharacter(out _, warn: true))
					{
						return false;
					}
				}

				if (documentation)
				{
					_documentationEnd = _offset;
				}
			}
			else if (next == '/' && Peek(1) == '*')
			{
				if (!SkipBlockComment(ref lineBreak))
				{
					return false;
				}
			}
			else
			{
				break;
			}
		}

		return true;
	}

	private bool SkipBlockComment(ref bool lineBreak)
	{
		TextPosition opening = Position;
		int depth = 0;
		while (_offset < _input.Length)
		{
			byte next = Peek(0);
			if (next == '/' && Peek(1) == '*')
			{
				if (++depth > _limits.MaxDepth)
				{
					return Fail(DiagnosticCodes.GBLD0011, Position, DiagnosticFactory.Text(_limits.MaxDepth));
				}

				Advance(2);
			}
			else if (next == '*' && Peek(1) == '/')
			{
				Advance(2);
				if (--depth == 0)
				{
					return true;
				}
			}
			else if (next is (byte)'\n' or (byte)'\r')
			{
				if (!ConsumeLineEnding())
				{
					return false;
				}

				lineBreak = true;
			}
			else if (!ConsumeCharacter(out _, warn: true))
			{
				return false;
			}
		}

		return Fail(DiagnosticCodes.GBLD0107, opening);
	}

	// Consumes LF or CR LF; a CR alone is an error.
	private bool ConsumeLineEnding()
	{
		if (Peek(0) == '\r')
		{
			if (Peek(1) != '\n')
			{
				return Fail(DiagnosticCodes.GBLD0005, Position);
			}

			_offset++;
		}

		_offset++;
		_line++;
		_column = 1;
		return true;
	}

	// Consumes one character of the same line and checks what the encoding rules ask of every character.
	private bool ConsumeCharacter(out Rune character, bool warn)
	{
		byte first = Peek(0);
		if (first is (>= 0x20 and < 0x7F) or (byte)'\t')
		{
			character = new Rune(first);
			Advance(1);
			return true;
		}

		if (Rune.DecodeFromUtf8(_input[_offset..], out character, out int length) != OperationStatus.Done)
		{
			return Fail(DiagnosticCodes.GBLD0001, Position);
		}

		int value = character.Value;
		if (IsNoncharacter(value))
		{
			return Fail(DiagnosticCodes.GBLD0003, Position, CodePoint(value));
		}

		if (value is (< 0x20 or 0x7F) and not ('\n' or '\r'))
		{
			return Fail(DiagnosticCodes.GBLD0004, Position, CodePoint(value));
		}

		if (value == '\r' && Peek(1) != '\n')
		{
			return Fail(DiagnosticCodes.GBLD0005, Position);
		}

		if (warn && value <= char.MaxValue && DiagnosticFactory.IsBidiControl((char)value))
		{
			Warn(DiagnosticCodes.GBLD0601, Position, CodePoint(value));
		}

		_offset += length;
		_column += character.Utf16SequenceLength;
		return true;
	}

	/// <summary>Says whether a code point is a noncharacter.</summary>
	/// <param name="value">The code point.</param>
	/// <returns><see langword="true"/> for a noncharacter.</returns>
	internal static bool IsNoncharacter(int value)
		=> (value & 0xFFFE) == 0xFFFE || value is >= 0xFDD0 and <= 0xFDEF;

	private static string CodePoint(int value)
		=> "U+" + value.ToString("X4", CultureInfo.InvariantCulture);

	private bool Fail(string code, TextPosition at, string? argument = null)
	{
		_failed = true;
		_diagnostics.Add(Diagnostic(code, at, argument));
		return false;
	}

	private readonly void Warn(string code, TextPosition at, string argument)
	{
		if (_diagnostics.HasRoom)
		{
			_diagnostics.Add(Diagnostic(code, at, argument));
		}
		else
		{
			_diagnostics.Drop();
		}
	}

	private readonly LodeDiagnostic Diagnostic(string code, TextPosition at, string? argument)
	{
		string excerpt = code == DiagnosticCodes.GBLD0001 ? string.Empty : Excerpt(_input, at.Offset);
		ReadOnlySpan<string> values = argument is null ? [] : new[] { argument };
		return DiagnosticFactory.Create(code, at.Line, at.Column, at.Offset, excerpt, _diagnostics.Source, values);
	}

	/// <summary>Gets the excerpt of a diagnostic: from the offset to the end of its line, cut and cleaned.</summary>
	/// <param name="input">The bytes of the input.</param>
	/// <param name="offset">Where the excerpt starts.</param>
	/// <returns>At most 80 code units, decoded from a bounded piece of the input.</returns>
	internal static string Excerpt(ReadOnlySpan<byte> input, int offset)
	{
		ReadOnlySpan<byte> rest = input[offset..];
		rest = rest[..Math.Min(rest.Length, EXCERPT_BYTES)];
		int end = rest.IndexOf((byte)'\n');
		if (end >= 0)
		{
			rest = rest[..(end > 0 && rest[end - 1] == '\r' ? end - 1 : end)];
		}

		return DiagnosticFactory.Clean(Encoding.UTF8.GetString(rest), 80);
	}
}
