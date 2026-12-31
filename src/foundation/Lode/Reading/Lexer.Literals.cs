// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <content>
/// Numbers, durations, dates, times, timestamps and bytes.
/// </content>
internal ref partial struct Lexer
{
	/// <summary>The length of the longest timestamp literal.</summary>
	private const int TEMPORAL_LIMIT = 33;

	// A token that starts with a digit, after an optional sign: a date or timestamp, a time, a duration or a number.
	private bool ReadLiteral(ref Token token)
	{
		int digits = Peek(0) is (byte)'+' or (byte)'-' ? 1 : 0;
		if (AreDigits(digits, 4) && Peek(digits + 4) == '-' && AreDigits(digits + 5, 1))
		{
			return ReadTemporal(ref token, date: true);
		}

		return AreDigits(digits, 2) && Peek(digits + 2) == ':' && AreDigits(digits + 3, 1)
			? ReadTemporal(ref token, date: false)
			: ReadNumber(ref token, digits);
	}

	private readonly bool AreDigits(int start, int count)
	{
		for (int index = 0; index < count; index++)
		{
			if (!char.IsAsciiDigit((char)Peek(start + index)))
			{
				return false;
			}
		}

		return true;
	}

	private bool ReadTemporal(ref Token token, bool date)
	{
		// A colon belongs to the literal only between digits; a plus sign only after the time of a timestamp began.
		int length = 1;
		bool timestamp = false;
		for (; ; length++)
		{
			byte next = Peek(length);
			timestamp |= date && next is (byte)'T' or (byte)'t';
			bool colon = next == ':' && (!date || timestamp) && AreDigits(length + 1, 1);
			bool point = next == '.' && AreDigits(length + 1, 1);
			if (!(IsIdentifierByte(next) || colon || point || (next == '+' && timestamp)))
			{
				break;
			}
		}

		LiteralStatus status = LiteralStatus.Malformed;
		if (length <= TEMPORAL_LIMIT)
		{
			Span<char> text = stackalloc char[TEMPORAL_LIMIT];
			text = text[..Encoding.ASCII.GetChars(_input.Slice(_offset, length), text)];
			if (timestamp)
			{
				status = StandardTags.ParseTimestamp(text, out DateTimeOffset value);
				token = token with { Kind = TokenKind.Timestamp, Value = value };
			}
			else if (date)
			{
				status = StandardTags.ParseDate(text, out DateOnly value);
				token = token with { Kind = TokenKind.Date, Value = value };
			}
			else
			{
				status = StandardTags.ParseTime(text, out TimeOnly value);
				token = token with { Kind = TokenKind.Time, Value = value };
			}
		}

		if (status != LiteralStatus.Valid)
		{
			return Fail(status == LiteralStatus.Nonexistent ? DiagnosticCodes.GBLD0116 : DiagnosticCodes.GBLD0115, Position);
		}

		Advance(length);
		return true;
	}

	private bool ReadNumber(ref Token token, int digits)
	{
		// The literal is the longest run that could belong to it, so that 1abc is one wrong literal and not two tokens.
		// Its length is checked while it is measured, before anything is made of it.
		int length = 1;
		for (; ; length++)
		{
			if (length > _limits.MaxNumberChars)
			{
				return Fail(DiagnosticCodes.GBLD0015, Position, DiagnosticFactory.Text(_limits.MaxNumberChars));
			}

			byte next = Peek(length);
			bool point = next == '.' && AreDigits(length + 1, 1);
			bool sign = next == '+' && Peek(length - 1) is (byte)'e' or (byte)'E' && AreDigits(length + 1, 1);
			if (!(IsIdentifierByte(next) || point || sign))
			{
				break;
			}
		}

		ReadOnlySpan<byte> bytes = _input.Slice(_offset, length);
		char[] text = new char[length];
		Encoding.ASCII.GetChars(bytes, text);
		bool read = bytes[digits..] is [(byte)'0', (byte)'x' or (byte)'b', ..]
			? ReadPrefixedInteger(ref token, text, digits)
			: HasUnit(bytes[digits..]) ? ReadDuration(ref token, text) : ReadDecimal(ref token, text);
		if (read)
		{
			Advance(length);
		}

		return read;
	}

	// Whether a decimal number is followed directly by the first letter of a unit, which makes the literal a duration.
	private static bool HasUnit(ReadOnlySpan<byte> text)
	{
		int index = SkipWhile(text, 0);
		if (index + 1 < text.Length && text[index] == '.')
		{
			index = SkipWhile(text, index + 1);
		}

		// An e belongs to the number only when the digits of an exponent follow it.
		if (index + 1 < text.Length && text[index] is (byte)'e' or (byte)'E')
		{
			int digits = index + (text[index + 1] is (byte)'+' or (byte)'-' ? 2 : 1);
			if (digits < text.Length && char.IsAsciiDigit((char)text[digits]))
			{
				index = SkipWhile(text, digits);
			}
		}

		return index < text.Length && text[index] is (byte)'d' or (byte)'h' or (byte)'m' or (byte)'s';

		static int SkipWhile(ReadOnlySpan<byte> text, int index)
		{
			while (index < text.Length && (char.IsAsciiDigit((char)text[index]) || text[index] == '_'))
			{
				index++;
			}

			return index;
		}
	}

	private bool ReadDuration(ref Token token, ReadOnlySpan<char> text)
	{
		TimeSpan value = default;
		LiteralStatus status = text[0] == '+' ? LiteralStatus.Malformed : StandardTags.ParseDuration(text, out value);
		token = token with { Kind = TokenKind.Duration, Value = value };
		return status == LiteralStatus.Valid
			|| Fail(status == LiteralStatus.NotWholeTicks ? DiagnosticCodes.GBLD0114 : DiagnosticCodes.GBLD0113, Position);
	}

	private bool ReadDecimal(ref Token token, ReadOnlySpan<char> text)
	{
		if (!StandardTags.TryNormalizeNumber(text, out string? normalized))
		{
			return Fail(DiagnosticCodes.GBLD0112, Position);
		}

		token = normalized.AsSpan().ContainsAny('.', 'e')
			? token with { Kind = TokenKind.Number, Value = normalized }
			: token with { Kind = TokenKind.Integer, Value = BigInteger.Parse(normalized, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) };
		return true;
	}

	private bool ReadPrefixedInteger(ref Token token, ReadOnlySpan<char> text, int sign)
	{
		bool hexadecimal = text[sign + 1] == 'x';
		ReadOnlySpan<char> body = text[(sign + 2)..];

		// The leading zero keeps the highest bit from being read as a sign.
		char[] digits = new char[body.Length + 1];
		digits[0] = '0';
		int count = 1;
		for (int index = 0; index < body.Length; index++)
		{
			bool digit = IsDigit(body[index], hexadecimal);
			bool separator = body[index] == '_' && index > 0 && index + 1 < body.Length
				&& IsDigit(body[index - 1], hexadecimal) && IsDigit(body[index + 1], hexadecimal);
			if (digit)
			{
				digits[count++] = body[index];
			}
			else if (!separator)
			{
				return Fail(DiagnosticCodes.GBLD0112, Position);
			}
		}

		if (count == 1)
		{
			return Fail(DiagnosticCodes.GBLD0112, Position);
		}

		ReadOnlySpan<char> significant = digits.AsSpan(0, count);
		BigInteger value = hexadecimal
			? BigInteger.Parse(significant, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
			: FromBits(significant);
		token = token with { Kind = TokenKind.Integer, Value = text[0] == '-' ? -value : value };
		return true;

		static bool IsDigit(char value, bool hexadecimal)
			=> hexadecimal ? char.IsAsciiHexDigit(value) : value is '0' or '1';
	}

	// The bits are packed into octets, the lowest first, and read as an unsigned number: linear in their count.
	private static BigInteger FromBits(ReadOnlySpan<char> bits)
	{
		byte[] octets = new byte[(bits.Length + 7) / 8];
		for (int place = 0; place < bits.Length; place++)
		{
			if (bits[^(place + 1)] == '1')
			{
				octets[place / 8] |= (byte)(1 << (place % 8));
			}
		}

		return new BigInteger(octets, isUnsigned: true);
	}

	// b"..." or x"...": on one line, without escapes. The size of the value is checked before it is decoded.
	private bool ReadBytes(ref Token token, bool hexadecimal)
	{
		TextPosition start = Position;
		Advance(1);
		TextPosition quote = Position;
		Advance(1);
		int content = _offset;

		// The longest text of a value of the largest size; a longer one is refused without reading on.
		long longest = hexadecimal ? 2L * _limits.MaxStringBytes : (_limits.MaxStringBytes + 2L) / 3 * 4;
		while (_offset < _input.Length && Peek(0) != '"' && Peek(0) is not ((byte)'\n' or (byte)'\r'))
		{
			if (_offset - content >= longest)
			{
				return Fail(DiagnosticCodes.GBLD0013, start, DiagnosticFactory.Text(_limits.MaxStringBytes));
			}

			if (!ConsumeCharacter(out _, warn: true))
			{
				return false;
			}
		}

		if (Peek(0) != '"')
		{
			return Peek(0) == '\r' && Peek(1) != '\n' ? ConsumeLineEnding() : Fail(DiagnosticCodes.GBLD0102, quote);
		}

		ReadOnlySpan<byte> bytes = _input[content.._offset];
		Advance(1);
		string text = Encoding.UTF8.GetString(bytes);
		byte[]? value;
		bool decoded;
		if (hexadecimal)
		{
			decoded = StandardTags.TryParseHex(text, out value);
		}
		else
		{
			decoded = StandardTags.TryParseBase64(text, out value);
		}

		if (!decoded || value is null)
		{
			return Fail(hexadecimal ? DiagnosticCodes.GBLD0118 : DiagnosticCodes.GBLD0117, start);
		}

		if (value.Length > _limits.MaxStringBytes)
		{
			return Fail(DiagnosticCodes.GBLD0013, start, DiagnosticFactory.Text(_limits.MaxStringBytes));
		}

		token = token with { Kind = TokenKind.Bytes, ByteLength = value.Length, Value = value };
		return true;
	}
}
