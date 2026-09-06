// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Walks a text and hands out, in order, the pieces that make up the text once its control sequences are taken out: runs of the original text, and runs of return strings that stand in for a sequence.
/// </summary>
/// <remarks>
/// <para>
/// A piece is either a slice of the original text (<see cref="Length"/> characters from <see cref="Start"/>, with <see cref="Repeat"/> zero) or <see cref="Repeat"/> copies of the return string. The caller
/// walks the text twice with two scanners: once to add up the length of the cleaned text, which is what the output limit is checked against before anything is built, and once to build it. Because both
/// walks go through this one type, the length that was checked is the length that is built.
/// </para>
/// </remarks>
internal ref struct TerminalTextEscapeScanner
{
	private const char ESC = '\u001b';

	private readonly ReadOnlySpan<char> _text;

	// The start of the run of original text that has not been handed out yet.
	private int _copied;

	// Where the search for the next escape character resumes.
	private int _search;

	// The return strings of a sequence whose preceding text run has been handed out and that are handed out next.
	private int _pendingRepeat;

	/// <summary>Initializes a new instance of the <see cref="TerminalTextEscapeScanner"/> struct.</summary>
	/// <param name="text">The text to walk.</param>
	internal TerminalTextEscapeScanner(ReadOnlySpan<char> text) => _text = text;

	/// <summary>Gets the index in the original text of the first character of the current piece.</summary>
	/// <value>The start of a slice of the original text; zero when the piece is a run of return strings.</value>
	internal int Start { get; private set; }

	/// <summary>Gets the number of characters of the original text in the current piece.</summary>
	/// <value>The length of the slice; zero when the piece is a run of return strings.</value>
	internal int Length { get; private set; }

	/// <summary>Gets the number of return strings in the current piece.</summary>
	/// <value>A positive count when the piece is a run of return strings; zero when it is a slice of the original text.</value>
	internal int Repeat { get; private set; }

	/// <summary>Gets a value that says whether the walk found anything that changes the text.</summary>
	/// <value><see langword="true"/> once a sequence has been removed or replaced; when it is still <see langword="false"/> at the end of the walk the cleaned text is the original text.</value>
	internal bool Changed { get; private set; }

	/// <summary>Gets a value that says whether the walk found a sequence that expands.</summary>
	/// <value><see langword="true"/> once a sequence that expands has been found; the output limit applies to the text only then.</value>
	internal bool Expands { get; private set; }

	/// <summary>Moves to the next piece.</summary>
	/// <returns><see langword="true"/> when there is a next piece; <see langword="false"/> when the end of the text has been reached.</returns>
	internal bool MoveNext()
	{
		Start = 0;
		Length = 0;
		Repeat = 0;

		if (_pendingRepeat > 0)
		{
			Repeat = _pendingRepeat;
			_pendingRepeat = 0;
			return true;
		}

		while (_search < _text.Length)
		{
			int offset = _text[_search..].IndexOf(ESC);
			if (offset < 0)
			{
				break;
			}

			int escape = _search + offset;
			TerminalTextSequence sequence = TerminalTextSequence.Read(_text, escape);
			if (sequence.Kind == TerminalTextSequenceKind.None)
			{
				_search = escape + 1;
				continue;
			}

			if (TakeSequence(escape, sequence))
			{
				return true;
			}
		}

		return TakeTail();
	}

	// Takes a sequence out: hands out the text in front of it, and what stands for it after that. False when there is nothing to hand out for either.
	private bool TakeSequence(int escape, TerminalTextSequence sequence)
	{
		int start = _copied;
		int lines = sequence.Kind is TerminalTextSequenceKind.NextLine or TerminalTextSequenceKind.InsertLine ? sequence.Count : 0;
		Changed = true;
		Expands |= sequence.Kind == TerminalTextSequenceKind.InsertLine;
		_copied = escape + sequence.Length;
		_search = _copied;

		if (escape > start)
		{
			Start = start;
			Length = escape - start;
			_pendingRepeat = lines;
			return true;
		}

		Repeat = lines;
		return lines > 0;
	}

	// Hands out the text after the last sequence that changed it.
	private bool TakeTail()
	{
		if (_copied >= _text.Length)
		{
			return false;
		}

		Start = _copied;
		Length = _text.Length - _copied;
		_copied = _text.Length;
		_search = _text.Length;
		return true;
	}
}
