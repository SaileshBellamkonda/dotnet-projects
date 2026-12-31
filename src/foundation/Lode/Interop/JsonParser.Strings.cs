// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Interop;

/// <content>Strings.</content>
internal ref partial struct JsonParser
{
	// Reads the string at a quote. The length is found first, so that a string that is too long is never made.
	private string? ReadString(int limit, string code)
	{
		TextPosition start = Position;
		Advance(1);
		int content = _offset;
		int column = _column;
		int bytes = 0;
		while (Peek() != '"')
		{
			if (!ReadCharacter(out Rune character))
			{
				return null;
			}

			bytes += character.Utf8SequenceLength;
			if (bytes > limit)
			{
				Fail(code, start, DiagnosticFactory.Text(limit));
				return null;
			}
		}

		int end = _offset;
		_offset = content;
		_column = column;
		byte[] text = new byte[bytes];
		int written = 0;
		while (_offset < end && ReadCharacter(out Rune character))
		{
			written += character.EncodeToUtf8(text.AsSpan(written));
		}

		Advance(1);
		return Encoding.UTF8.GetString(text);
	}

	// One character of a string, written as itself or as an escape.
	private bool ReadCharacter(out Rune character)
	{
		character = default;
		int first = Peek();
		if (first < 0x20)
		{
			return Unexpected("'\"'");
		}

		if (first == '\\')
		{
			return ReadEscape(out character);
		}

		if (!CheckCharacter(out character, out int length))
		{
			return false;
		}

		_offset += length;
		_column += character.Utf16SequenceLength;
		return true;
	}

	// Decodes the character at the current place, which I-JSON requires to be a scalar value and no noncharacter.
	private bool CheckCharacter(out Rune character, out int length)
	{
		if (Rune.DecodeFromUtf8(_input[_offset..], out character, out length) != OperationStatus.Done)
		{
			return Fail(DiagnosticCodes.GBLD0001, Position);
		}

		return !Lexer.IsNoncharacter(character.Value)
			|| Fail(DiagnosticCodes.GBLD0003, Position, "U+" + character.Value.ToString("X4", CultureInfo.InvariantCulture));
	}

	private bool ReadEscape(out Rune character)
	{
		character = default;
		TextPosition start = Position;
		Advance(1);
		int named = Peek() switch
		{
			'"' => '"',
			'\\' => '\\',
			'/' => '/',
			'b' => '\b',
			'f' => '\f',
			'n' => '\n',
			'r' => '\r',
			't' => '\t',
			_ => -1,
		};
		if (named >= 0)
		{
			Advance(1);
			character = new Rune(named);
			return true;
		}

		if (!ReadUnit(out int unit))
		{
			return false;
		}

		// A high surrogate is a scalar value together with the escape of a low one only.
		if (char.IsHighSurrogate((char)unit) && Peek() == '\\' && _offset + 1 < _input.Length && _input[_offset + 1] == 'u')
		{
			Advance(1);
			if (!ReadUnit(out int low))
			{
				return false;
			}

			unit = char.IsLowSurrogate((char)low) ? char.ConvertToUtf32((char)unit, (char)low) : unit;
		}

		return Rune.IsValid(unit) && !Lexer.IsNoncharacter(unit)
			? Scalar(unit, out character)
			: Fail(DiagnosticCodes.GBLD0105, start);
	}

	private static bool Scalar(int value, out Rune character)
	{
		character = new Rune(value);
		return true;
	}

	// The u and four hexadecimal digits of an escape, from the u.
	private bool ReadUnit(out int unit)
	{
		unit = 0;
		if (Peek() != 'u')
		{
			return Unexpected("an escape");
		}

		Advance(1);
		for (int digit = 0; digit < 4; digit++)
		{
			int next = Peek();
			if (next < 0 || !char.IsAsciiHexDigit((char)next))
			{
				return Unexpected("a hexadecimal digit");
			}

			unit = (unit * 16) + (next <= '9' ? next - '0' : (next | 0x20) - 'a' + 10);
			Advance(1);
		}

		return true;
	}
}
