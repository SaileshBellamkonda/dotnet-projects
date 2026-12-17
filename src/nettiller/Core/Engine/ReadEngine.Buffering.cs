// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

internal sealed partial class ReadEngine
{
	private Compiled[] Compile(IReadOnlyList<ReadPattern> patterns)
	{
		Compiled[] compiled = new Compiled[patterns.Count];
		for (int index = 0; index < compiled.Length; index++)
		{
			ReadPattern pattern = patterns[index];

			// A pattern made from a command is read once: keeping it would grow the cache of the session with every distinct command.
			compiled[index] = new Compiled(pattern.OneShot ? PatternCache.Build(pattern.Pattern, pattern.Options) : _patterns.Get(pattern.Pattern, pattern.Options), pattern);
		}

		return compiled;
	}

	private void Append(string chunk, int maxLength)
	{
		int allowed = maxLength - _buffer.Length;
		if (chunk.Length > allowed)
		{
			_buffer.Append(chunk.AsSpan(0, Math.Max(0, allowed)));
			throw OutputLimit.Exceeded(maxLength);
		}

		_buffer.Append(chunk);
	}

	// The leftmost match wins; of two matches at the same place the pattern that is listed first.
	private Candidate? FindFirst(Compiled[] compiled, int newStart)
	{
		if (compiled.Length == 0 || _buffer.Length == 0)
		{
			return null;
		}

		ReadOnlySpan<char> text = _buffer.Span;
		int windowStart = WindowStart(text, newStart);
		ReadOnlySpan<char> window = text[windowStart..];

		Candidate? best = null;
		for (int index = 0; index < compiled.Length; index++)
		{
			try
			{
				foreach (ValueMatch match in compiled[index].Regex.EnumerateMatches(window))
				{
					int matchStart = windowStart + match.Index;
					if (best is null || matchStart < best.Value.Start)
					{
						best = new Candidate(compiled[index].Pattern, matchStart, matchStart + match.Length);
					}

					break;
				}
			}
			catch (RegexMatchTimeoutException ex)
			{
				throw PatternTimeout(ex);
			}
		}

		return best;
	}

	// The match that ends last of all matches that end after a given position: the last prompt wins.
	private Candidate? FindLast(Compiled[] compiled, int newStart, int after)
	{
		ReadOnlySpan<char> text = _buffer.Span;
		int windowStart = WindowStart(text, newStart);
		ReadOnlySpan<char> window = text[windowStart..];

		Candidate? best = null;
		for (int index = 0; index < compiled.Length; index++)
		{
			try
			{
				foreach (ValueMatch match in compiled[index].Regex.EnumerateMatches(window))
				{
					int matchStart = windowStart + match.Index;
					int matchEnd = matchStart + match.Length;
					if (matchEnd > after && (best is null || matchEnd > best.Value.End))
					{
						best = new Candidate(compiled[index].Pattern, matchStart, matchEnd);
					}
				}
			}
			catch (RegexMatchTimeoutException ex)
			{
				throw PatternTimeout(ex);
			}
		}

		return best;
	}

	/// <summary>Takes what the transport has queued, and remembers the failure when the transport reports that it reached its own limit.</summary>
	/// <returns>The text that arrived.</returns>
	/// <exception cref="DeviceOutputLimitExceededException">The transport discarded output that arrived while it was not being read.</exception>
	private string TakeFromTransport()
	{
		try
		{
			return _transport.ReadAvailable();
		}
		catch (DeviceOutputLimitExceededException ex)
		{
			_transportOverflow = ex;
			throw;
		}
	}

	/// <summary>Takes the matches of <see cref="PreStripPattern"/> and then the terminal control sequences out of a text.</summary>
	/// <param name="text">The text.</param>
	/// <param name="maxLength">The most characters the cleaned text may have.</param>
	/// <returns>The cleaned text; <paramref name="text"/> itself when there is nothing to take out.</returns>
	/// <exception cref="DeviceReadException"><see cref="PreStripPattern"/> ran out of match time on the text.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The cleaned text would be longer than <paramref name="maxLength"/>.</exception>
	internal string RemoveControlSequences(string text, int maxLength)
	{
		if (PreStripPattern is { } unwanted)
		{
			try
			{
				text = unwanted.Replace(text, string.Empty);
			}
			catch (RegexMatchTimeoutException ex)
			{
				throw PatternTimeout(ex);
			}
		}

		return TerminalText.RemoveEscapeSequences(text, EnterSequence, maxLength);
	}

	// Takes what has arrived and cleans it; an empty string when nothing did, or when it adds nothing to what was already handed out.
	private async ValueTask<string> TakeChunkAsync(int maxLength, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		string arrived = TakeFromTransport();
		if (arrived.Length == 0)
		{
			return arrived;
		}

		RawLines?.Scan(arrived);
		// Sequences first: a device can put one inside a line end, and the line break that one leaves is a line end like any other.
		string text = RemoveEscapeSequences ? RemoveControlSequences(arrived, maxLength) : arrived;
		if (ReplaceLineEnds)
		{
			text = NormalizeArrival(text);
		}

		if (Transcript is { } transcript)
		{
			await transcript.ReadAsync(text).ConfigureAwait(false);
		}

		return text;
	}

	// Normalizes the line ends of one arrival as part of the stream it belongs to.
	private string NormalizeArrival(string arrived)
	{
		string text = _lineEndTail.Length == 0 ? arrived : _lineEndTail + arrived;
		try
		{
			string cleaned = Shown(text);
			cleaned = cleaned[cleaned.AsSpan().CommonPrefixLength(_shownForTail)..];

			int tailStart = Math.Max(text.AsSpan().TrimEnd("\r\n").Length, text.Length - MAX_LINE_END_TAIL);
			_lineEndTail = text[tailStart..];
			_shownForTail = _lineEndTail.Length == 0 ? string.Empty : Shown(_lineEndTail);
			return cleaned;
		}
		catch (RegexMatchTimeoutException ex)
		{
			throw PatternTimeout(ex);
		}
	}

	// A text as it is handed out while nothing follows it: what a later arrival can still change is left out. The returns that end it and that no line end takes may turn out to belong to one, so they break the line only once.
	// A line feed that no expression of the platform takes can change too when the separator is something else, because the expression may take it together with what comes next.
	private string Shown(string text)
	{
		// Nothing follows on a closed channel, so nothing can change.
		if (!_transport.IsAlive)
		{
			return TerminalText.ReplaceLineEnds(text, OutputNewLine, LineEndExpression);
		}

		bool feedsStay = LineEndExpression is null || string.Equals(OutputNewLine, "\n", StringComparison.Ordinal);
		int settled = text.AsSpan().TrimEnd(feedsStay ? "\r" : "\r\n").Length;
		if (LineEndExpression is { } sequences)
		{
			foreach (ValueMatch match in sequences.EnumerateMatches(text))
			{
				if (match.Length > 0)
				{
					settled = Math.Max(settled, match.Index + match.Length);
				}
			}
		}

		int shown = settled < text.Length && text[settled] == '\r' ? settled + 1 : settled;
		return TerminalText.ReplaceLineEnds(text[..shown], OutputNewLine, LineEndExpression);
	}

	// Waits for data for at most the given time, in slices of one second, and reports whether data arrived.
	private async ValueTask<bool> WaitAsync(TimeSpan wait, CancellationToken cancellationToken)
	{
		long start = _timeProvider.GetTimestamp();
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			TimeSpan remaining = wait - _timeProvider.GetElapsedTime(start);
			if (remaining <= TimeSpan.Zero)
			{
				return false;
			}

			if (await _transport.WaitForDataAsync(TimeSpanMath.Min(remaining, _maxWaitSlice), cancellationToken).ConfigureAwait(false))
			{
				return true;
			}

			if (!_transport.IsAlive)
			{
				return false;
			}
		}
	}
}
