// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Matches the lines that a session writes against the recorded lines as templates, in fuzzy mode, whatever the order, and releases the reads of the line that answers each.
/// </summary>
/// <remarks>
/// A written line is complete at its line ending; text without one is held until the rest of its line is written. A line is answered by the first recorded line that matches it and was not used yet, and, when all of those that match it were used, by the last of them again.
/// </remarks>
/// <param name="lines">The recorded lines, in the recorded order.</param>
/// <param name="masker">The masker that the text of a diff is masked with.</param>
internal sealed class LineReplayMatcher(IReadOnlyList<FuzzyLine> lines, SecretMasker masker) : IReplayMatcher
{
	private readonly StreamText _actual = new(tolerant: true);

	private readonly bool[] _used = new bool[lines.Count];

	private int _unused = lines.Count;

	private int _cursor;

	/// <inheritdoc/>
	public void Accept(string text, int writesAccepted, List<ReplayEvent> released)
	{
		_actual.Append(text);

		string pending = _actual.ViewFrom(_cursor);
		int lastLineFeed = pending.LastIndexOf('\n');
		if (lastLineFeed < 0)
		{
			return;
		}

		foreach (string command in pending[..lastLineFeed].Split('\n'))
		{
			Answer(command, writesAccepted, released);
		}

		_cursor += lastLineFeed + 1;
	}

	private void Answer(string command, int writesAccepted, List<ReplayEvent> released)
	{
		int index;
		try
		{
			index = Find(command);
		}
		catch (RegexMatchTimeoutException)
		{
			throw Mismatch(command, writesAccepted, timedOut: true);
		}

		if (index < 0)
		{
			throw Mismatch(command, writesAccepted, timedOut: false);
		}

		if (!_used[index])
		{
			_used[index] = true;
			_unused--;
		}

		released.AddRange(lines[index].Events);
	}

	private int Find(string command)
	{
		for (int index = 0; index < lines.Count; index++)
		{
			if (!_used[index] && lines[index].Template.IsMatch(command))
			{
				return index;
			}
		}

		for (int index = lines.Count - 1; index >= 0; index--)
		{
			if (_used[index] && lines[index].Template.IsMatch(command))
			{
				return index;
			}
		}

		return -1;
	}

	private ReplayMismatchException Mismatch(string command, int writesAccepted, bool timedOut) =>
		new(ReplayDiff.Fuzzy(command, writesAccepted, _unused, lines.Count, timedOut, masker)) { Mode = ReplayMode.Fuzzy };
}
