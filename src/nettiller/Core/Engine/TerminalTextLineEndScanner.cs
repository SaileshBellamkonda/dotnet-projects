// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Walks a text and finds, in order, its line ends: a line feed together with every carriage return directly in front of it.
/// </summary>
internal ref struct TerminalTextLineEndScanner
{
	private const char CARRIAGE_RETURN = '\r';

	private const char LINE_FEED = '\n';

	private readonly ReadOnlySpan<char> _text;

	/// <summary>Initializes a new instance of the <see cref="TerminalTextLineEndScanner"/> struct.</summary>
	/// <param name="text">The text to walk.</param>
	internal TerminalTextLineEndScanner(ReadOnlySpan<char> text) => _text = text;

	/// <summary>Gets the index of the first character of the current line end.</summary>
	/// <value>An index into the text.</value>
	internal int Start { get; private set; }

	/// <summary>Gets the number of characters of the current line end.</summary>
	/// <value>A positive count once <see cref="MoveNext"/> has returned <see langword="true"/>.</value>
	internal int Length { get; private set; }

	/// <summary>Moves to the next line end.</summary>
	/// <returns><see langword="true"/> when there is one.</returns>
	internal bool MoveNext()
	{
		int position = Start + Length;
		int offset = _text[position..].IndexOf(LINE_FEED);
		if (offset < 0)
		{
			return false;
		}

		int start = position + _text.Slice(position, offset).TrimEnd(CARRIAGE_RETURN).Length;
		Length = position + offset + 1 - start;
		Start = start;
		return true;
	}
}
