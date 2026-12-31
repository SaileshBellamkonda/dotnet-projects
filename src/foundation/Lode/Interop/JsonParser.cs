// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Interop;

/// <summary>
/// Reads the data of one JSON text.
/// </summary>
/// <remarks>
/// <para>
/// The open arrays and objects are in a list, not on the call stack. Each limit is checked before the value that
/// breaches it is made, and nothing is read after the first error, which stands where the input stops being the start of
/// a JSON text.
/// </para>
/// </remarks>
internal ref partial struct JsonParser
{
	private readonly ReadOnlySpan<byte> _input;
	private readonly LodeLimits _limits;
	private readonly DiagnosticBag _diagnostics;
	private readonly List<ContainerFrame> _open = [];
	private int _offset;
	private int _line;
	private int _column;
	private int _nodes;
	private bool _failed;

	/// <summary>Initializes a parser of a JSON text.</summary>
	/// <param name="utf8">The bytes of the text.</param>
	/// <param name="limits">The limits of the read.</param>
	/// <param name="diagnostics">Receives the error.</param>
	public JsonParser(ReadOnlySpan<byte> utf8, LodeLimits limits, DiagnosticBag diagnostics)
	{
		_input = utf8;
		_limits = limits;
		_diagnostics = diagnostics;
		_line = 1;
		_column = 1;
	}

	private readonly TextPosition Position => new(_line, _column, _offset);

	/// <summary>Reads the text.</summary>
	/// <returns>The value, or <see langword="null"/> after an error.</returns>
	public LodeNode? Parse()
	{
		if (_input.StartsWith("\uFEFF"u8))
		{
			Fail(DiagnosticCodes.GBLD0002, Position);
			return null;
		}

		while (!_failed)
		{
			// A value starts here; a container that has content is opened and its first value follows.
			LodeNode? value = ReadValue();
			while (value is not null && _open.Count > 0)
			{
				value = AfterValue(value);
			}

			if (value is not null)
			{
				EndText();
				return _failed ? null : value;
			}
		}

		return null;
	}

	// Gives the value of a scalar or empty container; null when a container was opened or after an error.
	private LodeNode? ReadValue()
	{
		SkipWhitespace();
		TextPosition start = Position;
		int first = Peek();
		if (first is not ('{' or '[' or '"' or '-' or 't' or 'f' or 'n') && !char.IsAsciiDigit((char)first))
		{
			Unexpected("a value");
			return null;
		}

		if (++_nodes > _limits.MaxNodes)
		{
			Fail(DiagnosticCodes.GBLD0012, start, DiagnosticFactory.Text(_limits.MaxNodes));
			return null;
		}

		switch (first)
		{
			case '{':
			case '[':
				return Open(first == '{', start);
			case '"':
				string? text = ReadString(_limits.MaxStringBytes, DiagnosticCodes.GBLD0013);
				return text is null ? null : new LodeString(text);
			case 't':
				return Word("true"u8) ? new LodeBoolean(true) : null;
			case 'f':
				return Word("false"u8) ? new LodeBoolean(false) : null;
			case 'n':
				return Word("null"u8) ? new LodeNull() : null;
			default:
				return ReadNumber();
		}
	}

	private LodeNode? Open(bool map, TextPosition start)
	{
		int depth = _open.Count + 1;
		if (depth > _limits.MaxDepth)
		{
			Fail(DiagnosticCodes.GBLD0011, start, DiagnosticFactory.Text(_limits.MaxDepth));
			return null;
		}

		ContainerFrame frame = map
			? new MapFrame { Depth = depth, Closer = TokenKind.RightBrace }
			: new ListFrame { Depth = depth, Closer = TokenKind.RightBracket };
		Advance(1);
		SkipWhitespace();
		if (Peek() == (map ? '}' : ']'))
		{
			Advance(1);
			return frame.Build();
		}

		_open.Add(frame);
		if (frame is MapFrame entries)
		{
			ReadName(entries);
		}

		return null;
	}

	// Adds a value to the innermost container; returns the container when it ends here.
	private LodeNode? AfterValue(LodeNode value)
	{
		ContainerFrame frame = _open[^1];
		frame.Add(value);
		SkipWhitespace();
		bool map = frame is MapFrame;
		if (Peek() == ',')
		{
			Advance(1);
			if (frame is MapFrame entries)
			{
				SkipWhitespace();
				ReadName(entries);
			}

			return null;
		}

		if (Peek() != (map ? '}' : ']'))
		{
			Unexpected(map ? "',' or '}'" : "',' or ']'");
			return null;
		}

		Advance(1);
		_open.RemoveAt(_open.Count - 1);
		return frame.Build();
	}

	// The name and the colon of a member.
	private void ReadName(MapFrame frame)
	{
		TextPosition start = Position;
		if (Peek() != '"')
		{
			Unexpected("a member name");
			return;
		}

		string? name = ReadString(_limits.MaxKeyBytes, DiagnosticCodes.GBLD0014);
		if (name is null)
		{
			return;
		}

		if (frame.Map.TryGet(name, out _))
		{
			Fail(DiagnosticCodes.GBLD0302, start, name);
			return;
		}

		frame.Map.Add(name, null);
		frame.Key = name;
		SkipWhitespace();
		if (Peek() != ':')
		{
			Unexpected("':'");
			return;
		}

		Advance(1);
	}

	private void EndText()
	{
		SkipWhitespace();
		if (_offset < _input.Length)
		{
			Unexpected("the end of the input");
		}
	}

	private bool Word(ReadOnlySpan<byte> word)
	{
		foreach (byte expected in word)
		{
			if (Peek() != expected)
			{
				return Unexpected(Encoding.ASCII.GetString(word));
			}

			Advance(1);
		}

		return true;
	}

	private LodeNode? ReadNumber()
	{
		TextPosition start = Position;
		bool integer = true;
		if (Peek() == '-')
		{
			Advance(1);
		}

		// A zero stands alone; what follows it is for the caller to refuse.
		if (Peek() == '0')
		{
			Advance(1);
		}
		else if (!Digits(start))
		{
			return null;
		}

		if (Peek() == '.')
		{
			integer = false;
			Advance(1);
			if (!Digits(start))
			{
				return null;
			}
		}

		if (Peek() is 'e' or 'E')
		{
			integer = false;
			Advance(1);
			if (Peek() is '+' or '-')
			{
				Advance(1);
			}

			if (!Digits(start))
			{
				return null;
			}
		}

		if (!WithinNumber(start))
		{
			return null;
		}

		string text = Encoding.ASCII.GetString(_input[start.Offset.._offset]);
		return integer ? new LodeInteger(BigInteger.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture)) : new LodeNumber(text);
	}

	// One digit or more; stops as soon as the number is too long.
	private bool Digits(TextPosition start)
	{
		if (!char.IsAsciiDigit((char)Peek()))
		{
			return Unexpected("a digit");
		}

		while (char.IsAsciiDigit((char)Peek()))
		{
			Advance(1);
			if (!WithinNumber(start))
			{
				return false;
			}
		}

		return true;
	}

	private bool WithinNumber(TextPosition start)
		=> _offset - start.Offset <= _limits.MaxNumberChars
			|| Fail(DiagnosticCodes.GBLD0015, start, DiagnosticFactory.Text(_limits.MaxNumberChars));

	private readonly int Peek()
		=> _offset < _input.Length ? _input[_offset] : -1;

	private void Advance(int count)
	{
		_offset += count;
		_column += count;
	}

	private void SkipWhitespace()
	{
		while (Peek() is ' ' or '\t' or '\r' or '\n')
		{
			if (Peek() == '\n')
			{
				_offset++;
				_line++;
				_column = 1;
			}
			else
			{
				Advance(1);
			}
		}
	}

	// The input stops being JSON here; a byte that is no character of I-JSON has its own code.
	private bool Unexpected(string expected)
	{
		if (_offset < _input.Length && !CheckCharacter(out _, out _))
		{
			return false;
		}

		return Fail(DiagnosticCodes.GBLD0309, Position, _offset < _input.Length ? "expected " + expected : "unexpected end of input, expected " + expected);
	}

	private bool Fail(string code, TextPosition at, params ReadOnlySpan<string> values)
	{
		if (!_failed)
		{
			_failed = true;
			string excerpt = code == DiagnosticCodes.GBLD0001 ? string.Empty : Lexer.Excerpt(_input, at.Offset);
			_diagnostics.Add(DiagnosticFactory.Create(code, at.Line, at.Column, at.Offset, excerpt, _diagnostics.Source, values));
		}

		return false;
	}
}
