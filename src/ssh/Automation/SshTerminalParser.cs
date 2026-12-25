// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace GoldBull.Ssh.Automation;

/// <summary>
/// Splits terminal output into text and control functions, piece by piece as it arrives.
/// </summary>
/// <remarks>
/// <para>
/// A character or control function that is split between two pieces is kept until its end arrives. A control function
/// that passes its bound, or is malformed, is dropped and reading goes on; no input makes the parser throw. BEL ends an
/// operating system command as ST does. One instance reads one stream and is not for concurrent use.
/// </para>
/// <para>
/// Specification: Ecma-48 (5th edition) sections 5.3, 5.4 and 5.6, at
/// <see href="https://ecma-international.org/publications-and-standards/standards/ecma-48/"/>.
/// </para>
/// </remarks>
public sealed class SshTerminalParser
{
	private const char ESCAPE = '\u001b';
	private const char STRING_TERMINATOR = '\u009c';

	private readonly SshTerminalEncoding _encoding;
	private readonly int _maximumSequence;
	private readonly int _maximumString;

	// The bytes of a UTF-8 character whose end has not arrived.
	private readonly byte[] _partial = new byte[4];
	private int _partialLength;

	// The open control function: its state, what its content is so far and its length in bytes.
	private readonly StringBuilder _content = new();
	private State _state;
	private char _opener;
	private int _length;

	/// <summary>Creates a parser.</summary>
	/// <param name="encoding">How the bytes encode characters.</param>
	/// <param name="maximumSequenceLength">The most bytes of one control sequence.</param>
	/// <param name="maximumStringLength">The most bytes of one control string.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a length is not positive.</exception>
	// Gap OPS-G7.
	public SshTerminalParser(SshTerminalEncoding encoding = SshTerminalEncoding.Utf8, int maximumSequenceLength = 4096, int maximumStringLength = 65536)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSequenceLength);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumStringLength);
		_encoding = encoding;
		_maximumSequence = maximumSequenceLength;
		_maximumString = maximumStringLength;
	}

	private enum State
	{
		Ground,
		Escape,
		Sequence,
		ControlString,
		StringEscape,
	}

	/// <summary>Gets how many bytes are kept of something that has not ended yet.</summary>
	/// <value>Never more than the larger bound.</value>
	public int HeldBytes => _partialLength + (_state == State.Ground ? 0 : _length);

	/// <summary>Reads the next piece of the output.</summary>
	/// <param name="data">The bytes, which are not kept beyond what is still open.</param>
	/// <returns>The parts that ended in this piece, in their order; adjacent text may come in one part or several.</returns>
	public IReadOnlyList<SshTerminalToken> Parse(ReadOnlySpan<byte> data)
	{
		List<SshTerminalToken> tokens = [];
		StringBuilder text = new();

		if (_encoding == SshTerminalEncoding.EightBit)
		{
			foreach (byte value in data)
			{
				Read((char)value, 1, tokens, text);
			}
		}
		else
		{
			Decode(data, tokens, text);
		}

		Flush(tokens, text);

		return tokens;
	}

	private static void Flush(List<SshTerminalToken> tokens, StringBuilder text)
	{
		if (text.Length > 0)
		{
			tokens.Add(new SshTerminalToken { Kind = SshTerminalTokenKind.Text, Text = text.ToString() });
			text.Clear();
		}
	}

	private static void Add(List<SshTerminalToken> tokens, StringBuilder text, SshTerminalToken token)
	{
		Flush(tokens, text);
		tokens.Add(token);
	}

	private void Decode(ReadOnlySpan<byte> data, List<SshTerminalToken> tokens, StringBuilder text)
	{
		Span<byte> character = stackalloc byte[4];
		Span<char> pair = stackalloc char[2];

		while (_partialLength > 0 || !data.IsEmpty)
		{
			// What was held, followed by as much of the new bytes as one character can take.
			int held = _partialLength;
			int added = Math.Min(data.Length, 4 - held);
			_partial.AsSpan(0, held).CopyTo(character);
			data[..added].CopyTo(character[held..]);

			OperationStatus status = Rune.DecodeFromUtf8(character[..(held + added)], out Rune rune, out int used);

			if (status == OperationStatus.NeedMoreData)
			{
				character[..(held + added)].CopyTo(_partial);
				_partialLength = held + added;

				return;
			}

			// The replacement character stands for what is not UTF-8.
			_partialLength = 0;

			// What was held started a character, so at least all of it was used.
			data = data[(used - held)..];

			if (rune.IsBmp)
			{
				Read((char)rune.Value, rune.Utf8SequenceLength, tokens, text);
			}
			else
			{
				_ = rune.EncodeToUtf16(pair);
				Read(pair[0], 2, tokens, text);
				Read(pair[1], 2, tokens, text);
			}
		}
	}

	private void Read(char character, int bytes, List<SshTerminalToken> tokens, StringBuilder text)
	{
		switch (_state)
		{
			case State.Ground:
				Ground(character, bytes, tokens, text);

				return;
			case State.Escape:
				AfterEscape(character, bytes, tokens, text);

				return;
			case State.Sequence:
				InSequence(character, bytes, tokens, text);

				return;
			case State.StringEscape:
				if (character == '\\')
				{
					EndString(tokens, text);
				}
				else
				{
					// The string is broken off, and the escape opens what comes now.
					Open(State.Escape, ESCAPE, 1);
					AfterEscape(character, bytes, tokens, text);
				}

				return;
			default:
				InString(character, bytes, tokens, text);

				return;
		}
	}

	private void Open(State state, char opener, int bytes)
	{
		_state = state;
		_opener = opener;
		_length = bytes;
		_content.Clear();
	}

	// False when the function passed its bound, which drops it.
	private bool Grow(int bytes, int maximum)
	{
		_length += bytes;

		if (_length <= maximum)
		{
			return true;
		}

		_state = State.Ground;
		_content.Clear();

		return false;
	}

	private void Ground(char character, int bytes, List<SshTerminalToken> tokens, StringBuilder text)
	{
		if (character == ESCAPE)
		{
			Open(State.Escape, ESCAPE, bytes);
		}
		else if (character is >= '\u0080' and <= '\u009f')
		{
			// A C1 control is what ESC and the byte 0x40 below it stand for.
			Introduce((char)(character - 0x40), bytes, tokens, text);
		}
		else if (character is >= ' ' and not '\u007f' or >= '\b' and <= '\r')
		{
			text.Append(character);
		}
		else
		{
			Add(tokens, text, new SshTerminalToken { Kind = SshTerminalTokenKind.Control, Final = character });
		}
	}

	private void Introduce(char code, int bytes, List<SshTerminalToken> tokens, StringBuilder text)
	{
		if (code == '[')
		{
			Open(State.Sequence, code, bytes);
		}
		else if (code is 'P' or ']' or '^' or '_' or 'X')
		{
			Open(State.ControlString, code, bytes);
		}
		else
		{
			_state = State.Ground;
			Add(tokens, text, new SshTerminalToken { Kind = SshTerminalTokenKind.Control, Final = code });
		}
	}

	private void AfterEscape(char character, int bytes, List<SshTerminalToken> tokens, StringBuilder text)
	{
		if (character is >= ' ' and <= '/')
		{
			// An intermediate byte of an escape sequence, which names no function that matters here.
			_opener = character;
			_ = Grow(bytes, _maximumSequence);
		}
		else if (character is >= '0' and <= '~')
		{
			// After an intermediate byte the character names no opener.
			if (_opener == ESCAPE)
			{
				Introduce(character, _length + bytes, tokens, text);
			}
			else
			{
				_state = State.Ground;
				Add(tokens, text, new SshTerminalToken { Kind = SshTerminalTokenKind.Control, Final = character });
			}
		}
		else
		{
			_state = State.Ground;
			Ground(character, bytes, tokens, text);
		}
	}

	private void InSequence(char character, int bytes, List<SshTerminalToken> tokens, StringBuilder text)
	{
		bool parameter = character is >= '0' and <= '?';

		if (character is >= '@' and <= '~')
		{
			_state = State.Ground;
			Add(tokens, text, Sequence(character));
		}
		else if ((parameter && (_content.Length == 0 || _content[^1] >= '0')) || character is >= ' ' and <= '/')
		{
			if (Grow(bytes, _maximumSequence))
			{
				_content.Append(character);
			}
		}
		else
		{
			// Malformed: the sequence is dropped and the character is read as if none were open.
			_state = State.Ground;
			Ground(character, bytes, tokens, text);
		}
	}

	private SshTerminalToken Sequence(char final)
	{
		string content = _content.ToString();
		int split = 0;

		while (split < content.Length && content[split] >= '0')
		{
			split++;
		}

		char? marker = split > 0 && content[0] >= '<' ? content[0] : null;
		string parameters = content[(marker is null ? 0 : 1)..split];

		return new SshTerminalToken
		{
			Kind = SshTerminalTokenKind.ControlSequence,
			PrivateMarker = marker,
			Parameters = parameters.Length == 0 ? [] : [.. parameters.Split(';').Select(Number)],
			Intermediates = content[split..],
			Final = final,
		};
	}

	// The digits at the start; null for none, which takes the default.
	private static int? Number(string parameter)
	{
		long number = 0;
		int digits = 0;

		while (digits < parameter.Length && char.IsAsciiDigit(parameter[digits]))
		{
			number = Math.Min((number * 10) + (parameter[digits++] - '0'), int.MaxValue);
		}

		return digits == 0 ? null : (int)number;
	}

	private void InString(char character, int bytes, List<SshTerminalToken> tokens, StringBuilder text)
	{
		// Gap OPS-G6.
		if (character == STRING_TERMINATOR || (character == '\a' && _opener == ']'))
		{
			EndString(tokens, text);
		}
		else if (character == ESCAPE)
		{
			_state = State.StringEscape;
		}
		else if (Grow(bytes, _maximumString))
		{
			_content.Append(character);
		}
	}

	private void EndString(List<SshTerminalToken> tokens, StringBuilder text)
	{
		_state = State.Ground;
		Add(tokens, text, new SshTerminalToken { Kind = SshTerminalTokenKind.ControlString, Text = _content.ToString(), Final = _opener });
		_content.Clear();
	}
}
