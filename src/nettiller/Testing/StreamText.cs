// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The text of a stream that arrives in pieces, in the form in which it is compared: as it is (strict) or normalized (tolerant), kept so that what was compared once is not compared again.
/// </summary>
/// <remarks>
/// <para>
/// Normalizing removes the terminal escape sequences (<c>ESC [</c>, parameter characters, intermediate characters and one final character), turns a carriage return and a line feed, and a carriage return alone, into a line feed, turns a run of spaces and tabs into one space,
/// and removes the spaces at the start and at the end of a line.
/// </para>
/// <para>
/// The text up to the last line feed is <i>settled</i>: normalized once and kept. The text after it is <i>pending</i>, because a later piece can still change how it is normalized (a line feed that completes a carriage return, spaces that turn out to end a line). The tail is the pending
/// text normalized as it stands, without the spaces at its end, since those would be removed if a line ending followed. The compared text is the settled text followed by the tail; whatever is settled never changes, and the compared text only grows.
/// </para>
/// <para>
/// A piece can end in the middle of an escape sequence (<c>ESC</c>, <c>ESC [</c>, parameter and intermediate characters, and no final character yet). That incomplete end is held out of the tail: the next piece completes it, or shows that it is no sequence, and then it is text. When the stream ends
/// the held end is dropped, since a sequence that is never finished is no text. The same holds for the recorded writes, which are cut into pieces as they were recorded.
/// </para>
/// <para>In strict mode nothing is normalized and everything is settled at once.</para>
/// </remarks>
/// <param name="tolerant"><see langword="true"/> to normalize; <see langword="false"/> to compare the text as it is.</param>
internal sealed class StreamText(bool tolerant)
{
	private const char ESCAPE = '\u001b';

	private char[] _settled = new char[256];

	private int _settledLength;

	private string _pending = string.Empty;

	/// <summary>Gets the text that will not change any more.</summary>
	/// <value>The settled text; it ends with a line feed, or is empty.</value>
	internal ReadOnlySpan<char> Settled => _settled.AsSpan(0, _settledLength);

	/// <summary>Gets the normalized text after the last line feed, without the spaces at its end.</summary>
	/// <value>The tail; always empty in strict mode.</value>
	internal string Tail { get; private set; } = string.Empty;

	/// <summary>Gets the length of the compared text.</summary>
	/// <value>The length of the settled text plus the length of the tail.</value>
	internal int Length => _settledLength + Tail.Length;

	/// <summary>Normalizes text as the tolerant mode compares it.</summary>
	/// <param name="raw">The text; it is taken to start at the start of a line.</param>
	/// <returns>The normalized text; spaces or tabs at its end are dropped.</returns>
	internal static string Normalize(ReadOnlySpan<char> raw)
	{
		StringBuilder text = new(raw.Length);
		bool space = false;
		bool lineStart = true;

		for (int index = 0; index < raw.Length; index++)
		{
			char current = raw[index];
			int sequenceEnd = current == ESCAPE ? SequenceEnd(raw, index) : -1;
			if (sequenceEnd >= 0)
			{
				index = sequenceEnd;
				continue;
			}

			if (current == '\r')
			{
				if (index + 1 < raw.Length && raw[index + 1] == '\n')
				{
					index++;
				}

				current = '\n';
			}

			if (current is ' ' or '\t')
			{
				space = true;
				continue;
			}

			if (current == '\n')
			{
				space = false;
				lineStart = true;
				_ = text.Append('\n');
				continue;
			}

			if (space && !lineStart)
			{
				_ = text.Append(' ');
			}

			space = false;
			lineStart = false;
			_ = text.Append(current);
		}

		return text.ToString();
	}

	/// <summary>Adds text that arrived.</summary>
	/// <param name="text">The text, as it arrived.</param>
	internal void Append(string text)
	{
		if (!tolerant)
		{
			AppendSettled(text);
			return;
		}

		_pending += text;
		int lineFeed = _pending.LastIndexOf('\n');
		if (lineFeed >= 0)
		{
			AppendSettled(Normalize(_pending.AsSpan(0, lineFeed + 1)));
			_pending = _pending[(lineFeed + 1)..];
		}

		int held = IncompleteSequenceStart(_pending);
		Tail = Normalize(held < 0 ? _pending : _pending.AsSpan(0, held));
	}

	/// <summary>Gets the compared text from a position to its end.</summary>
	/// <param name="offset">The position, from 0 to <see cref="Length"/>.</param>
	/// <returns>The text; it is as stable as the compared text, so a position stays valid while text is added.</returns>
	internal string ViewFrom(int offset) =>
		offset < _settledLength ? string.Concat(Settled[offset..], Tail) : Tail[(offset - _settledLength)..];

	// The index of the final character of the escape sequence that starts at the index, or -1 when no complete sequence starts there.
	private static int SequenceEnd(ReadOnlySpan<char> raw, int start)
	{
		int index = start + 1;
		if (index >= raw.Length || raw[index] != '[')
		{
			return -1;
		}

		index = SkipParameters(raw, index + 1);
		return index < raw.Length && raw[index] is >= '@' and <= '~' ? index : -1;
	}

	// The index of the escape character that the text ends in the middle of the sequence of, or -1 when it ends in none: a lone escape character, or one followed by a bracket, parameter characters and intermediate characters and nothing else. Only the last escape character can be it.
	private static int IncompleteSequenceStart(ReadOnlySpan<char> raw)
	{
		int start = raw.LastIndexOf(ESCAPE);
		if (start < 0)
		{
			return -1;
		}

		if (start + 1 >= raw.Length)
		{
			return start;
		}

		return raw[start + 1] == '[' && SkipParameters(raw, start + 2) >= raw.Length ? start : -1;
	}

	// The index after the parameter characters and the intermediate characters that start at the index.
	private static int SkipParameters(ReadOnlySpan<char> raw, int index)
	{
		while (index < raw.Length && raw[index] is >= '0' and <= '?')
		{
			index++;
		}

		while (index < raw.Length && raw[index] is >= ' ' and <= '/')
		{
			index++;
		}

		return index;
	}

	private void AppendSettled(string text)
	{
		if (_settledLength + text.Length > _settled.Length)
		{
			Array.Resize(ref _settled, Math.Max(_settled.Length * 2, _settledLength + text.Length));
		}

		text.CopyTo(_settled.AsSpan(_settledLength));
		_settledLength += text.Length;
	}
}
