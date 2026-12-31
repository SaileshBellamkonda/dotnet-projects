// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;

namespace GoldBull.Lode.Reading;

/// <content>
/// Quoted, raw and multi-line strings.
/// </content>
internal ref partial struct Lexer
{
	/// <summary>Makes the text of an identifier, directive name or string that this lexer returned.</summary>
	/// <param name="token">The token.</param>
	/// <returns>The text, with escapes applied, margins removed and line endings as LF.</returns>
	public readonly string GetText(Token token)
	{
		if (token.Value is not TextRange range)
		{
			return Encoding.ASCII.GetString(_input.Slice(token.End - token.ByteLength, token.ByteLength));
		}

		ReadOnlySpan<byte> content = _input[range.Start..range.End];
		byte[] text = new byte[token.ByteLength];
		int written = 0;
		bool escapes = token.Kind != TokenKind.RawString;
		bool multiline = token.Kind == TokenKind.MultilineString;
		bool lineStart = multiline;
		int index = 0;
		while (index < content.Length)
		{
			if (lineStart)
			{
				index += MarginLength(content[index..], range.Margin);
				lineStart = false;
			}
			else if (content[index] == '\r')
			{
				index++;
			}
			else if (escapes && content[index] == '\\')
			{
				_ = TryReadEscape(content[index..], out int value, out int length);
				written += new Rune(value).EncodeToUtf8(text.AsSpan(written));
				index += length;
			}
			else
			{
				lineStart = multiline && content[index] == '\n';
				text[written++] = content[index++];
			}
		}

		return Encoding.UTF8.GetString(text, 0, written);
	}

	// The bytes to drop at the start of a line of a multi-line string: the margin, or all of a line that has only
	// whitespace and is shorter than the margin.
	private static int MarginLength(ReadOnlySpan<byte> line, int margin)
	{
		int blank = 0;
		while (blank < margin && blank < line.Length && line[blank] is (byte)' ' or (byte)'\t')
		{
			blank++;
		}

		return blank;
	}

	/// <summary>Reads the text of an interpolated string up to its end or to the next interpolation.</summary>
	/// <param name="start">Where the string starts.</param>
	/// <param name="bytes">The length of the text of the string so far; receives the new length.</param>
	/// <param name="text">The text of this part, with escapes applied.</param>
	/// <param name="interpolation">Whether a <c>${</c> ends the part, which is read; otherwise the closing quote is.</param>
	/// <returns><see langword="false"/> after an error.</returns>
	public bool ReadTemplatePart(TextPosition start, ref int bytes, out string text, out bool interpolation)
	{
		text = string.Empty;
		interpolation = false;
		ArrayBufferWriter<byte> part = new();
		while (!_failed && _offset < _input.Length)
		{
			byte next = Peek(0);
			if (next == '"' || (next == '$' && Peek(1) == '{'))
			{
				interpolation = next == '$';
				Advance(interpolation ? 2 : 1);
				text = Encoding.UTF8.GetString(part.WrittenSpan);
				return true;
			}

			if (next is (byte)'\n' or (byte)'\r')
			{
				break;
			}

			if (next == '\t')
			{
				return Fail(DiagnosticCodes.GBLD0103, Position);
			}

			int from = _offset;
			int length = bytes;
			if (next == '\\' && Peek(1) == '$')
			{
				part.Write("$"u8);
				bytes++;
				Advance(2);
			}
			else if (next == '\\')
			{
				if (!ConsumeEscape(ref bytes))
				{
					return false;
				}

				_ = TryReadEscape(_input[from.._offset], out int value, out _);
				part.Advance(new Rune(value).EncodeToUtf8(part.GetSpan(4)));
			}
			else
			{
				if (!ConsumeStringCharacter(ref bytes))
				{
					return false;
				}

				part.Write(_input.Slice(from, bytes - length));
			}

			if (bytes > _limits.MaxStringBytes)
			{
				return Fail(DiagnosticCodes.GBLD0013, start, DiagnosticFactory.Text(_limits.MaxStringBytes));
			}
		}

		return !_failed && (Peek(0) == '\r' && Peek(1) != '\n' ? ConsumeLineEnding() : Fail(DiagnosticCodes.GBLD0102, start));
	}

	private bool ReadQuotedString(ref Token token, TokenKind kind)
	{
		TextPosition quote = Position;
		Advance(1);
		int content = _offset;
		int bytes = 0;
		while (_offset < _input.Length)
		{
			byte next = Peek(0);
			if (next == '"')
			{
				token = token with { Kind = kind, ByteLength = bytes, Value = new TextRange(content, _offset) };
				Advance(1);
				return true;
			}

			if (next is (byte)'\n' or (byte)'\r')
			{
				break;
			}

			if (next == '\t')
			{
				return Fail(DiagnosticCodes.GBLD0103, Position);
			}

			if (!(next == '\\' ? ConsumeEscape(ref bytes) : ConsumeStringCharacter(ref bytes)))
			{
				return false;
			}

			if (bytes > _limits.MaxStringBytes)
			{
				return Fail(DiagnosticCodes.GBLD0013, quote, DiagnosticFactory.Text(_limits.MaxStringBytes));
			}
		}

		return Peek(0) == '\r' && Peek(1) != '\n' ? ConsumeLineEnding() : Fail(DiagnosticCodes.GBLD0102, quote);
	}

	private bool ConsumeStringCharacter(ref int bytes)
	{
		if (!ConsumeCharacter(out Rune character, warn: true))
		{
			return false;
		}

		bytes += character.Utf8SequenceLength;
		return true;
	}

	private bool ConsumeEscape(ref int bytes)
	{
		OperationStatus status = TryReadEscape(_input[_offset..], out int value, out int length);
		if (status == OperationStatus.InvalidData)
		{
			// The excerpt shows what follows; the message names the backslash and the character after it.
			return Fail(DiagnosticCodes.GBLD0104, Position, Peek(1) is >= 0x21 and < 0x7F ? "\\" + (char)Peek(1) : "\\");
		}

		if (status != OperationStatus.Done)
		{
			return Fail(DiagnosticCodes.GBLD0105, Position);
		}

		bytes += new Rune(value).Utf8SequenceLength;
		Advance(length);
		return true;
	}

	// Reads the escape at the start of the text, which begins with a backslash. InvalidData is no escape of the
	// language; DestinationTooSmall is an escape that yields no scalar value or a noncharacter.
	private static OperationStatus TryReadEscape(ReadOnlySpan<byte> text, out int value, out int length)
	{
		length = 2;
		value = text.Length < 2 ? -1 : text[1] switch
		{
			(byte)'"' => '"',
			(byte)'\\' => '\\',
			(byte)'/' => '/',
			(byte)'b' => '\b',
			(byte)'f' => '\f',
			(byte)'n' => '\n',
			(byte)'r' => '\r',
			(byte)'t' => '\t',
			_ => -1,
		};

		if (value >= 0)
		{
			return OperationStatus.Done;
		}

		if (text.Length < 3 || text[1] != 'u')
		{
			return OperationStatus.InvalidData;
		}

		if (text[2] == '{')
		{
			int close = text[3..Math.Min(text.Length, 10)].IndexOf((byte)'}');
			if (close < 1 || !TryReadHex(text.Slice(3, close), out value) || value > 0x10FFFF)
			{
				return OperationStatus.InvalidData;
			}

			length = 4 + close;
		}
		else
		{
			if (text.Length < 6 || !TryReadHex(text.Slice(2, 4), out value))
			{
				return OperationStatus.InvalidData;
			}

			length = 6;
			if (char.IsHighSurrogate((char)value) && text.Length >= 12 && text[6] == '\\' && text[7] == 'u'
				&& TryReadHex(text.Slice(8, 4), out int low) && char.IsLowSurrogate((char)low))
			{
				value = char.ConvertToUtf32((char)value, (char)low);
				length = 12;
			}
		}

		return Rune.IsValid(value) && !IsNoncharacter(value) ? OperationStatus.Done : OperationStatus.DestinationTooSmall;
	}

	private static bool TryReadHex(ReadOnlySpan<byte> digits, out int value)
	{
		value = 0;
		foreach (byte digit in digits)
		{
			if (!char.IsAsciiHexDigit((char)digit))
			{
				return false;
			}

			value = (value * 16) + (digit <= '9' ? digit - '0' : (digit | 0x20) - 'a' + 10);
		}

		return true;
	}

	private bool ReadRawString(ref Token token, int hashes)
	{
		TextPosition start = Position;
		Advance(2 + hashes);
		int content = _offset;
		int bytes = 0;
		while (_offset < _input.Length)
		{
			byte next = Peek(0);
			if (next == '"')
			{
				int closing = 0;
				while (closing < hashes && Peek(1 + closing) == '#')
				{
					closing++;
				}

				if (closing == hashes)
				{
					token = token with { Kind = TokenKind.RawString, ByteLength = bytes, Value = new TextRange(content, _offset) };
					Advance(1 + hashes);
					return true;
				}
			}

			if (next is (byte)'\n' or (byte)'\r')
			{
				if (!ConsumeLineEnding())
				{
					return false;
				}

				bytes++;
			}
			else if (!ConsumeStringCharacter(ref bytes))
			{
				return false;
			}

			if (bytes > _limits.MaxStringBytes)
			{
				return Fail(DiagnosticCodes.GBLD0013, start, DiagnosticFactory.Text(_limits.MaxStringBytes));
			}
		}

		return Fail(DiagnosticCodes.GBLD0106, start);
	}

	private bool ReadMultilineString(ref Token token)
	{
		TextPosition opening = Position;
		Advance(3);
		if (_offset == _input.Length)
		{
			return Fail(DiagnosticCodes.GBLD0110, opening);
		}

		if (Peek(0) is not ((byte)'\n' or (byte)'\r'))
		{
			return Fail(DiagnosticCodes.GBLD0108, Position);
		}

		if (!ConsumeLineEnding())
		{
			return false;
		}

		// The margin is that of the closing line, so it is looked for before the content is checked in order.
		int content = _offset;
		int margin = FindClosingLine(_input[content..], out int closingLine);
		int end = content;
		int bytes = 0;
		int lines = 0;
		while (closingLine < 0 || _offset < content + closingLine)
		{
			if (lines++ > 0)
			{
				bytes++;
			}

			if (!ReadMultilineLine(margin, ref bytes, out end))
			{
				return false;
			}

			if (bytes > _limits.MaxStringBytes)
			{
				return Fail(DiagnosticCodes.GBLD0013, opening, DiagnosticFactory.Text(_limits.MaxStringBytes));
			}

			if (_offset == _input.Length)
			{
				return Fail(DiagnosticCodes.GBLD0110, opening);
			}

			if (!ConsumeLineEnding())
			{
				return false;
			}
		}

		Advance(margin + 3);
		token = token with { Kind = TokenKind.MultilineString, ByteLength = bytes, Value = new TextRange(content, end, margin) };
		return true;
	}

	// Checks one line of content up to its line ending, and counts the bytes of its part of the value.
	private bool ReadMultilineLine(int margin, ref int bytes, out int end)
	{
		end = _offset;
		int blank = 0;
		while (Peek(blank) is (byte)' ' or (byte)'\t')
		{
			blank++;
		}

		bool onlyWhitespace = _offset + blank == _input.Length || Peek(blank) is (byte)'\n' or (byte)'\r';
		if (margin >= 0)
		{
			int dropped = MarginLength(_input[_offset..], margin);
			if (dropped < margin && !onlyWhitespace)
			{
				return Fail(DiagnosticCodes.GBLD0109, Position);
			}

			Advance(dropped);
		}

		int quotes = 0;
		while (_offset < _input.Length && Peek(0) is not ((byte)'\n' or (byte)'\r'))
		{
			quotes = Peek(0) == '"' ? quotes + 1 : 0;
			if (quotes == 3)
			{
				_offset -= 2;
				_column -= 2;
				return Fail(DiagnosticCodes.GBLD0111, Position);
			}

			if (!(Peek(0) == '\\' ? ConsumeEscape(ref bytes) : ConsumeStringCharacter(ref bytes)))
			{
				return false;
			}

			if (bytes > _limits.MaxStringBytes)
			{
				break;
			}
		}

		end = _offset;
		return true;
	}

	// Finds the first line whose first characters after whitespace are three quotes. Returns the length of that
	// whitespace, or -1 with a negative offset when no such line exists.
	private static int FindClosingLine(ReadOnlySpan<byte> content, out int offset)
	{
		int start = 0;
		while (true)
		{
			ReadOnlySpan<byte> line = content[start..];
			int blank = line.IndexOfAnyExcept((byte)' ', (byte)'\t');
			if (blank >= 0 && line[blank..].StartsWith("\"\"\""u8))
			{
				offset = start;
				return blank;
			}

			int end = line.IndexOf((byte)'\n');
			if (end < 0)
			{
				offset = -1;
				return -1;
			}

			start += end + 1;
		}
	}
}
