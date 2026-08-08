// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Reads the text of a regular expression that the engine accepted into the small model that the backtracking check works on.
/// </summary>
/// <remarks>
/// <para>
/// The parser never throws and its work is bounded: it reads each character once, keeps at most <see cref="MAX_ITEMS"/> elements
/// and nests at most <see cref="MAX_DEPTH"/> groups deep. It returns <see langword="null"/>, and the check then stays silent, for a
/// pattern that is over a bound or uses a construct the model does not cover: a back-reference, a conditional group, a Unicode
/// property or category, a subtracted character class, a control-character escape and the option that makes white space and
/// <c>#</c> comments insignificant.
/// </para>
/// <para>
/// The option that ignores case is modelled: a character, a class or a range read while it is in force holds both cases of each ASCII
/// letter (and the lower-case and upper-case form of a literal character above ASCII), from the option to the end of the group that
/// holds it, or inside the group that it is written on (<c>(?i:...)</c>); <c>(?-i)</c> turns it off again.
/// </para>
/// <para>
/// A pattern that is read can still hold a part about which the model says nothing reliable: a quantifier, <c>?</c> and one with a
/// greatest number included, inside a look-around or an atomic group; a quantifier after a comment, which the engine applies to what
/// stands before the comment; a class subtraction written after a single character; and a <c>[:</c> inside a class, where the engine
/// can skip a bracketed name. <see cref="TryParse(string, out bool)"/> tells of such a part; the model is the same either way.
/// </para>
/// </remarks>
internal sealed class PatternParser
{
	internal const int MAX_DEPTH = 32;
	internal const int MAX_ITEMS = 4096;

	private const int REPETITION_LIMIT = 100_000;
	private const int HEX_BYTE_DIGITS = 2;
	private const int HEX_CHARACTER_DIGITS = 4;
	private const int OCTAL_DIGITS = 3;

	private readonly string _text;
	private int _position;
	private int _items;
	private bool _failed;
	private bool _ignoreCase;
	private int _unexaminedDepth;
	private bool _hasUnexaminedPart;

	private PatternParser(string text)
	{
		_text = text;
	}

	/// <summary>
	/// Reads a pattern.
	/// </summary>
	/// <param name="pattern">The text of the pattern.</param>
	/// <returns>The alternatives of the pattern, or <see langword="null"/> when the pattern is over a bound or uses a construct that the model does not cover.</returns>
	internal static PatternAlternation? TryParse(string pattern) => TryParse(pattern, out _);

	/// <summary>
	/// Reads a pattern and tells whether it holds a part that the model does not describe reliably.
	/// </summary>
	/// <param name="pattern">The text of the pattern.</param>
	/// <param name="hasUnexaminedPart">Receives whether such a part was read; it says nothing when the method returns <see langword="null"/>.</param>
	/// <returns>The alternatives of the pattern, or <see langword="null"/> when the pattern is over a bound or uses a construct that the model does not cover.</returns>
	internal static PatternAlternation? TryParse(string pattern, out bool hasUnexaminedPart)
	{
		ArgumentNullException.ThrowIfNull(pattern);

		PatternParser parser = new(pattern);
		PatternAlternation root = parser.ParseAlternation(0);
		hasUnexaminedPart = parser._hasUnexaminedPart;
		return parser._failed || parser._position != pattern.Length ? null : root;
	}

	private bool AtEnd => _position >= _text.Length;

	private static PatternAlternation Empty() => new([new PatternSequence([])]);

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

	private void Fail()
	{
		_failed = true;
	}

	private PatternAlternation ParseAlternation(int depth)
	{
		if (depth > MAX_DEPTH)
		{
			Fail();
			return Empty();
		}

		// An option set inside the group lasts to the end of the group, the later alternatives included.
		bool ignoreCase = _ignoreCase;
		List<PatternSequence> alternatives = [ParseSequence(depth)];
		while (!_failed && !AtEnd && _text[_position] == '|')
		{
			_position++;
			alternatives.Add(ParseSequence(depth));
		}

		_ignoreCase = ignoreCase;
		return new PatternAlternation([.. alternatives]);
	}

	private PatternSequence ParseSequence(int depth)
	{
		List<PatternItem> items = [];
		while (!_failed && !AtEnd && _text[_position] is not ('|' or ')'))
		{
			PatternItem? item = ParseItem(depth);
			if (item is null)
			{
				Fail();
				break;
			}

			items.Add(item);
			_items++;
			if (_items > MAX_ITEMS)
			{
				Fail();
			}
		}

		return new PatternSequence([.. items]);
	}

	private PatternItem? ParseItem(int depth)
	{
		char c = _text[_position];
		CharacterSet set = CharacterSet.Empty;
		PatternAlternation? group = null;
		bool zeroWidth = false;
		bool opaque = false;
		bool comment = _text.AsSpan(_position).StartsWith("(?#", StringComparison.Ordinal);
		switch (c)
		{
			case '(':
				if (!TryParseGroup(depth, out group, out zeroWidth, out opaque))
				{
					return null;
				}

				break;
			case '[':
				set = ParseClass();
				break;
			case '\\':
				ParseEscape(out set, out zeroWidth);
				break;
			case '.':
				_position++;
				set = CharacterSet.Dot;
				break;
			case '^':
			case '$':
				_position++;
				zeroWidth = true;
				break;
			case '*':
			case '+':
			case '?':
				return null;
			default:
				_position++;
				set = Literal(c);
				break;
		}

		if (_failed)
		{
			return null;
		}

		(int min, int max) = ParseQuantifier();
		_hasUnexaminedPart |= (min != 1 || max != 1) && (comment || _unexaminedDepth > 0);
		return new PatternItem(set, group, zeroWidth || max == 0, opaque, min, max);
	}

	private bool TryParseGroup(int depth, out PatternAlternation? group, out bool zeroWidth, out bool opaque)
	{
		group = null;
		zeroWidth = false;
		opaque = false;
		bool ignoreCase = _ignoreCase;
		_position++;
		if (!AtEnd && _text[_position] == '?')
		{
			if (!TryReadGroupKind(out zeroWidth, out opaque, out bool complete))
			{
				return false;
			}

			if (complete)
			{
				return true;
			}
		}

		// The options of a group that is written with them, such as (?i:...), end with the group.
		// The content of a look-around or an atomic group is not examined for repetitions; the quantifier of the group itself is read after it.
		int unexamined = zeroWidth || opaque ? 1 : 0;
		_unexaminedDepth += unexamined;
		PatternAlternation inner = ParseAlternation(depth + 1);
		_unexaminedDepth -= unexamined;
		_ignoreCase = ignoreCase;
		if (_failed || AtEnd || _text[_position] != ')')
		{
			Fail();
			return false;
		}

		_position++;
		group = zeroWidth ? null : inner;
		return true;
	}

	private bool TryReadGroupKind(out bool zeroWidth, out bool opaque, out bool complete)
	{
		zeroWidth = false;
		opaque = false;
		complete = false;
		if (_position + 1 >= _text.Length)
		{
			Fail();
			return false;
		}

		char kind = _text[_position + 1];
		switch (kind)
		{
			case ':':
				_position += 2;
				return true;
			case '=':
			case '!':
				_position += 2;
				zeroWidth = true;
				return true;
			case '>':
				_position += 2;
				opaque = true;
				return true;
			case '#':
				return SkipComment(out zeroWidth, out complete);
			case '<':
				return ReadAngleGroup(out zeroWidth);
			case '\'':
				return SkipName('\'', 2);
			default:
				return ReadOptions(out zeroWidth, out complete);
		}
	}

	private bool SkipComment(out bool zeroWidth, out bool complete)
	{
		zeroWidth = true;
		complete = true;
		int close = _text.IndexOf(')', _position);
		if (close < 0)
		{
			Fail();
			return false;
		}

		_position = close + 1;
		return true;
	}

	private bool ReadAngleGroup(out bool zeroWidth)
	{
		zeroWidth = false;
		if (_position + 2 < _text.Length && _text[_position + 2] is '=' or '!')
		{
			_position += 3;
			zeroWidth = true;
			return true;
		}

		return SkipName('>', 2);
	}

	private bool SkipName(char terminator, int prefix)
	{
		int close = _text.IndexOf(terminator, _position + prefix);
		if (close < 0)
		{
			Fail();
			return false;
		}

		_position = close + 1;
		return true;
	}

	private bool ReadOptions(out bool zeroWidth, out bool complete)
	{
		zeroWidth = false;
		complete = false;
		int i = _position + 1;
		bool turnedOff = false;
		bool? ignoreCase = null;
		while (i < _text.Length && _text[i] is 'i' or 'm' or 'n' or 's' or 'x' or '-')
		{
			if (_text[i] == 'x')
			{
				Fail();
				return false;
			}

			turnedOff |= _text[i] == '-';
			ignoreCase = _text[i] == 'i' ? !turnedOff : ignoreCase;
			i++;
		}

		if (i >= _text.Length || _text[i] is not (')' or ':') || i == _position + 1)
		{
			Fail();
			return false;
		}

		bool standalone = _text[i] == ')';
		_position = i + 1;
		zeroWidth = standalone;
		complete = standalone;
		_ignoreCase = ignoreCase ?? _ignoreCase;
		return true;
	}

	private (int Min, int Max) ParseQuantifier()
	{
		if (AtEnd)
		{
			return (1, 1);
		}

		int min;
		int max;
		switch (_text[_position])
		{
			case '*':
				_position++;
				(min, max) = (0, -1);
				break;
			case '+':
				_position++;
				(min, max) = (1, -1);
				break;
			case '?':
				_position++;
				(min, max) = (0, 1);
				break;
			case '{':
				if (!TryParseBraces(out min, out max))
				{
					return (1, 1);
				}

				break;
			default:
				return (1, 1);
		}

		if (!AtEnd && _text[_position] == '?')
		{
			_position++;
		}

		return (min, max);
	}

	private bool TryParseBraces(out int min, out int max)
	{
		min = 1;
		max = 1;
		int i = _position + 1;
		if (!TryReadNumber(ref i, out int low))
		{
			return false;
		}

		int high = low;
		if (i < _text.Length && _text[i] == ',')
		{
			i++;
			if (!TryReadNumber(ref i, out high))
			{
				high = -1;
			}
		}

		if (i >= _text.Length || _text[i] != '}')
		{
			return false;
		}

		_position = i + 1;
		min = low;
		max = high;
		return true;
	}

	private bool TryReadNumber(ref int index, out int value)
	{
		value = 0;
		int start = index;
		while (index < _text.Length && char.IsAsciiDigit(_text[index]))
		{
			value = Math.Min(REPETITION_LIMIT, (value * 10) + (_text[index] - '0'));
			index++;
		}

		return index > start;
	}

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
