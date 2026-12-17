// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

internal sealed partial class PatternParser
{
	private static bool TryClassEscape(char escape, out CharacterSet set)
	{
		switch (escape)
		{
			case 'd':
				set = CharacterSet.Digit;
				return true;
			case 'D':
				set = CharacterSet.Digit.Complement();
				return true;
			case 'w':
				set = CharacterSet.Word;
				return true;
			case 'W':
				set = CharacterSet.Word.Complement();
				return true;
			case 's':
				set = CharacterSet.Space;
				return true;
			case 'S':
				set = CharacterSet.Space.Complement();
				return true;
			default:
				set = CharacterSet.Empty;
				return false;
		}
	}

	private static bool TryNamedCharacter(char escape, out char value)
	{
		switch (escape)
		{
			case 'n':
				value = '\n';
				return true;
			case 'r':
				value = '\r';
				return true;
			case 't':
				value = '\t';
				return true;
			case 'f':
				value = '\f';
				return true;
			case 'v':
				value = '\v';
				return true;
			case 'a':
				value = '\a';
				return true;
			case 'e':
				value = '\u001B';
				return true;
			default:
				value = '\0';
				return false;
		}
	}

	private CharacterSet Literal(char c) => _ignoreCase ? CharacterSet.OfIgnoringCase(c) : CharacterSet.Of(c);

	private static bool IsOctalDigit(char c) => c is >= '0' and <= '7';

	private static int HexValue(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

	private void ParseEscape(out CharacterSet set, out bool zeroWidth)
	{
		set = CharacterSet.Empty;
		zeroWidth = false;
		_position++;
		if (AtEnd)
		{
			Fail();
			return;
		}

		char escape = _text[_position++];
		if (TryClassEscape(escape, out set))
		{
			return;
		}

		if (escape is 'b' or 'B' or 'A' or 'z' or 'Z' or 'G')
		{
			zeroWidth = true;
			return;
		}

		if (TryReadCharacterEscape(escape, out char value))
		{
			set = Literal(value);
		}
	}

	private bool TryReadCharacterEscape(char escape, out char value)
	{
		value = '\0';
		if (TryNamedCharacter(escape, out value))
		{
			return true;
		}

		switch (escape)
		{
			case 'x':
				return TryReadHex(HEX_BYTE_DIGITS, out value);
			case 'u':
				return TryReadHex(HEX_CHARACTER_DIGITS, out value);
			case '0':
				value = ReadOctal();
				return true;
			case 'k':
			case 'p':
			case 'P':
			case 'c':
				Fail();
				return false;
			default:
				if (char.IsAsciiDigit(escape))
				{
					Fail();
					return false;
				}

				value = escape;
				return true;
		}
	}

	private bool TryReadHex(int digits, out char value)
	{
		value = '\0';
		if (_position + digits > _text.Length)
		{
			Fail();
			return false;
		}

		int result = 0;
		for (int i = 0; i < digits; i++)
		{
			char c = _text[_position + i];
			if (!char.IsAsciiHexDigit(c))
			{
				Fail();
				return false;
			}

			result = (result * 16) + HexValue(c);
		}

		_position += digits;
		value = (char)result;
		return true;
	}

	private char ReadOctal()
	{
		int result = 0;
		int taken = 1;
		while (taken < OCTAL_DIGITS && !AtEnd && IsOctalDigit(_text[_position]))
		{
			result = (result * 8) + (_text[_position] - '0');
			_position++;
			taken++;
		}

		return (char)result;
	}

	private CharacterSet ParseClass()
	{
		_position++;
		bool negate = !AtEnd && _text[_position] == '^';
		if (negate)
		{
			_position++;
		}

		CharacterSet set = CharacterSet.Empty;
		bool first = true;
		while (!AtEnd)
		{
			char c = _text[_position];
			if (c == ']' && !first)
			{
				_position++;
				return negate ? set.Complement() : set;
			}

			if (c == '-' && _position + 1 < _text.Length && _text[_position + 1] == '[')
			{
				Fail();
				return CharacterSet.Empty;
			}

			first = false;
			_hasUnexaminedPart |= _text.AsSpan(_position).StartsWith("[:", StringComparison.Ordinal);
			if (!TryReadMember(out CharacterSet member, out char single, out bool isSingle))
			{
				Fail();
				return CharacterSet.Empty;
			}

			if (isSingle)
			{
				member = Literal(single);
			}

			if (isSingle && _position + 1 < _text.Length && _text[_position] == '-' && _text[_position + 1] != ']')
			{
				_position++;

				// An unescaped [ here starts a subtraction, which the model reads as the end of a range.
				_hasUnexaminedPart |= _text[_position] == '[';
				if (!TryReadMember(out _, out char upper, out bool upperIsSingle) || !upperIsSingle)
				{
					Fail();
					return CharacterSet.Empty;
				}

				member = _ignoreCase ? CharacterSet.Range(single, upper).FoldCase() : CharacterSet.Range(single, upper);
			}

			set = set.Union(member);
		}

		Fail();
		return CharacterSet.Empty;
	}

	private bool TryReadMember(out CharacterSet set, out char single, out bool isSingle)
	{
		set = CharacterSet.Empty;
		single = '\0';
		isSingle = false;
		char c = _text[_position++];
		if (c != '\\')
		{
			single = c;
			set = CharacterSet.Of(c);
			isSingle = true;
			return true;
		}

		if (AtEnd)
		{
			return false;
		}

		char escape = _text[_position++];
		if (TryClassEscape(escape, out set))
		{
			return true;
		}

		if (escape == 'b')
		{
			single = '\b';
		}
		else if (!TryReadCharacterEscape(escape, out single))
		{
			return false;
		}

		set = CharacterSet.Of(single);
		isSingle = true;
		return true;
	}
}
