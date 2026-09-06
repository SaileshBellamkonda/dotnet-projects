// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Remembers the lines of what a device wrote that a terminal would not show the way their text reads: a line that a carriage return that ends no line splits, and a line that holds a character or a sequence that can rewrite what is shown
/// (<see cref="TerminalForms.HoldsUnsafe"/>). The read engine turns such a return into a line break and takes sequences out on some platforms, which can leave a value on a line of its own, away from the keyword that a redaction rule needs in front of it.
/// </summary>
/// <remarks>
/// The text is given as it was received, chunk after chunk, before its line ends are normalized and its sequences are taken out. A line ends at a line feed. A carriage return that belongs to a line end (before a line feed, or directly after one) splits
/// nothing, and neither does one before which the line showed nothing (<see cref="TerminalForms.ShowsText"/>): it takes nothing away from what follows it. The tracker is used by one session, which runs one operation at a time.
/// </remarks>
internal sealed class RawLineTracker
{
	// Beyond these the tracker no longer knows which lines were rewritten, and says so.
	private const int MAX_LINES = 4096;

	private const int MAX_PIECE_CHARS = 65536;

	private const int MAX_CHARS = 1_048_576;

	private readonly List<string[]> _lines = [];

	// The line that has not ended: the pieces that a lone carriage return completed, and the piece that is being read.
	private readonly List<string> _pieces = [];

	private readonly StringBuilder _piece = new();

	private bool _pendingReturn;

	private bool _controls;

	private bool _cut;

	// Whether the line that has not ended has shown something, in what is held or in what was forgotten.
	private bool _shown;

	private char _previous;

	private int _lineChars;

	private int _keptChars;

	/// <summary>Gets whether more was rewritten than the tracker keeps.</summary>
	/// <value><see langword="true"/> until <see cref="Forget"/>.</value>
	internal bool Overflowed { get; private set; }

	/// <summary>Gets whether a rewritten line was seen since the last <see cref="Forget"/>.</summary>
	/// <value><see langword="true"/> when <see cref="HiddenKeys"/> can have an answer, or the tracker has overflowed.</value>
	internal bool Any => Overflowed || Rewritten().Any();

	/// <summary>Reads the next chunk of received text.</summary>
	/// <param name="chunk">The chunk, with its line ends and sequences as the device sent them.</param>
	internal void Scan(ReadOnlySpan<char> chunk)
	{
		foreach (char current in chunk)
		{
			if (current == '\r')
			{
				_pendingReturn |= _previous != '\n';
			}
			else if (current == '\n')
			{
				_pendingReturn = false;
				Complete();
			}
			else
			{
				if (_pendingReturn)
				{
					_pendingReturn = false;

					// A line that was cut can have shown anything.
					_shown = _shown || _cut || TerminalForms.ShowsText(_piece.ToString());
					if (_shown)
					{
						_pieces.Add(_piece.ToString());
						_ = _piece.Clear();
						_controls = true;
					}
				}

				Append(current);
			}

			_previous = current;
		}
	}

	/// <summary>Gets the keys of the text that must not be handed out as it stands: every piece of every rewritten line, and the line whole, as it was received and as the engine makes it where it takes sequences and backspaces out.</summary>
	/// <param name="scrub">Masks the secrets of the session in a text, as they are masked in what is handed out.</param>
	/// <returns>The keys. Each piece has its own: a form of the whole line can read a sequence across a return that the engine makes a line end of. The whole line has keys too: where the engine makes no line end of a return, the pieces are handed out as one.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="scrub"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// No rule and no form of the line is asked whether there is anything to mask: where a terminal, a rule and the engine can each read a line differently, what survives of it cannot be told.
	/// </remarks>
	internal IReadOnlyList<string> HiddenKeys(Func<string, string> scrub)
	{
		ArgumentNullException.ThrowIfNull(scrub);

		HashSet<string> keys = new(StringComparer.Ordinal);
		foreach (string text in Rewritten().SelectMany(static pieces => pieces.Append(string.Concat(pieces))))
		{
			Add(keys, text, scrub);

			// In the order of the engine: the sequences first, which can bring a line end with them and can complete another sequence by going, then the backspaces, which can too.
			foreach (string part in TerminalText.RemoveBackspaces(TerminalText.RemoveEscapeSequences(text, "\n")).Split('\n'))
			{
				Add(keys, part, scrub);
			}
		}

		return [.. keys];
	}

	/// <summary>Determines whether a line that is about to be handed out shows a part of what must not be handed out.</summary>
	/// <param name="keys">The keys that <see cref="HiddenKeys"/> returned.</param>
	/// <param name="line">The line, in any form: control characters, escape sequences and white space are left out of the comparison.</param>
	/// <returns><see langword="true"/> when what the line holds is a part of one of the keys; never for a line that holds nothing.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="keys"/> or <paramref name="line"/> is <see langword="null"/>.</exception>
	internal static bool Shows(IReadOnlyList<string> keys, string line)
	{
		ArgumentNullException.ThrowIfNull(keys);
		ArgumentNullException.ThrowIfNull(line);

		string key = Key(line);
		return key.Length > 0 && keys.Any(hidden => hidden.Contains(key, StringComparison.Ordinal));
	}

	/// <summary>Forgets what was rewritten, once none of it is still to be handed out. What is known of the last character, which decides what the next carriage return does, is kept.</summary>
	internal void Forget()
	{
		_shown = _shown || _cut || TerminalForms.ShowsText(_piece.ToString());
		_lines.Clear();
		Restart();
		_keptChars = 0;
		Overflowed = false;
	}

	// The characters of a text that are no control characters, sequences or white space, so that what the engine took out, replaced or split makes no difference to a comparison.
	private static string Key(string text) => string.Concat(TerminalForms.Stripped(text).Where(static character => !char.IsWhiteSpace(character)));

	// What is handed out can have the secrets of the session masked or not, and the mask is made wherever the control characters of the line stood, so the line is kept in each of these forms.
	private static void Add(HashSet<string> keys, string text, Func<string, string> scrub)
	{
		foreach (string key in (string[])[Key(text), Key(scrub(text)), Key(scrub(TerminalForms.Stripped(text)))])
		{
			if (key.Length > 0)
			{
				_ = keys.Add(key);
			}
		}
	}

	private static bool IsRewritten(string[] pieces) => pieces.Length > 1 || TerminalForms.HoldsUnsafe(pieces[0]);

	private IEnumerable<string[]> Rewritten()
	{
		foreach (string[] line in _lines)
		{
			yield return line;
		}

		if (Unended() is { } unended && IsRewritten(unended))
		{
			yield return unended;
		}
	}

	private string[]? Unended() => _pieces.Count == 0 && _piece.Length == 0 ? null : [.. _pieces, _piece.ToString()];

	private void Append(char current)
	{
		_controls |= char.IsControl(current) && current != '\t';
		if (_piece.Length < MAX_PIECE_CHARS && _lineChars < MAX_CHARS)
		{
			_ = _piece.Append(current);
			_lineChars++;
		}
		else
		{
			_cut = true;
		}

		// A line that was cut is a line the tracker does not know: when something can rewrite it, nothing can be told about what it shows.
		Overflowed |= _cut && _controls;
	}

	private void Complete()
	{
		if (Unended() is { } line && IsRewritten(line))
		{
			if (_lines.Count >= MAX_LINES || _keptChars + _lineChars > MAX_CHARS)
			{
				Overflowed = true;
			}
			else
			{
				_lines.Add(line);
				_keptChars += _lineChars;
			}
		}

		Restart();
		_shown = false;
	}

	private void Restart()
	{
		_pieces.Clear();
		_ = _piece.Clear();
		_controls = false;
		_cut = false;
		_lineChars = 0;
	}
}
