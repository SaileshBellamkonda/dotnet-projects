// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Reads from a device transport until a <see cref="ReadSpec"/> is satisfied: the one place where waiting for a device happens.
/// </summary>
/// <remarks>
/// <para>
/// <b>Pattern first, then settle.</b> A read ends as soon as one of its patterns matches the text, and then watches the channel for the settle time of the specification, or of the pattern that matched
/// when it names one: text that follows a prompt the device repaints a moment later is seen too, and the last prompt wins. A settle time of zero (the default for a command) ends the read at the first match. A prompt that arrives in pieces
/// is assembled (<see cref="ReadSpec.AssemblePrompt"/>). A read that matched returns the text up to the end of the match; what follows stays in the engine for the next read.
/// </para>
/// <para>
/// <b>Cost.</b> A chunk is appended to a growing buffer and only the tail is matched: the new text plus a bounded window before it, started at a line boundary so that a pattern anchored to the start
/// of a line keeps its meaning. The total work is linear in the amount of text, however many chunks it arrives in.
/// </para>
/// <para>
/// <b>Waiting.</b> Nothing sleeps. Every wait is <see cref="IDeviceTransport.WaitForDataAsync"/> for the time that is left, cut into slices of at most one second so that a cancellation is seen within a
/// second even by a transport that does not observe its token, and all time is measured with the <see cref="TimeProvider"/> of the session. The timeout of a specification is absolute: it counts from the start of
/// the read and does not restart when text arrives. A read that is cancelled throws <see cref="OperationCanceledException"/>; the session decides what that does to its state.
/// </para>
/// <para>
/// <b>Line ends.</b> Each arrival is cleaned as it comes, control sequences first and line ends after them, and nothing is held back for a line end that might be cut in two. The line-end characters that ended what arrived are read
/// again in front of the next arrival, and what was already handed out for them is left out, so a line end that two arrivals share counts once however far apart they are.
/// </para>
/// <para>
/// <b>Limits.</b> The text of a read is counted once, as the caller sees it (after line feeds are normalized and escape sequences are removed), against <see cref="ReadSpec.MaxLength"/>. A read that reaches the limit returns the text up to it with <see cref="ReadResult.Truncated"/> set and discards the
/// rest, because the device may still be sending and the state of the channel is no longer known. A read that times out keeps what it collected for the next read.
/// </para>
/// <para>
/// The engine belongs to one session and is not thread safe.
/// </para>
/// </remarks>
internal sealed partial class ReadEngine
{
	// Matching starts this far before the new text, at a line boundary, so a prompt that arrives in pieces is found.
	private const int WINDOW_LOOKBACK = 2048;

	// A line longer than this is not searched back to its start.
	private const int WINDOW_HARD_CAP = 65536;

	// How much of the line-end characters that ended an arrival is read again with the next one: more than any line end of a device has, and a bound for a device that prints nothing else.
	private const int MAX_LINE_END_TAIL = 16;

	private static readonly TimeSpan _maxWaitSlice = TimeSpan.FromSeconds(1);

	private readonly IDeviceTransport _transport;

	private readonly TimeProvider _timeProvider;

	private readonly PatternCache _patterns;

	private readonly ReadBuffer _buffer = new();

	private DeviceOutputLimitExceededException? _transportOverflow;

	// The carriage returns and line feeds that ended what has arrived, and what was handed out for them.
	private string _lineEndTail = string.Empty;

	private string _shownForTail = string.Empty;

	/// <summary>Initializes a new instance of the <see cref="ReadEngine"/> class.</summary>
	/// <param name="transport">The open transport; the engine reads from it and does not own it.</param>
	/// <param name="timeProvider">The clock every wait and every timeout is measured with.</param>
	/// <param name="patterns">The expressions of the session.</param>
	internal ReadEngine(IDeviceTransport transport, TimeProvider timeProvider, PatternCache patterns)
	{
		ArgumentNullException.ThrowIfNull(transport);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(patterns);

		_transport = transport;
		_timeProvider = timeProvider;
		_patterns = patterns;
	}

	/// <summary>Gets or sets whether line feeds are normalized.</summary>
	/// <value><see langword="true"/> by default.</value>
	internal bool ReplaceLineEnds { get; set; } = true;

	/// <summary>Gets or sets what remembers the lines of what is received that a terminal would not show the way their text reads.</summary>
	/// <value>The tracker of a session that redacts its output, or <see langword="null"/> (the default).</value>
	internal RawLineTracker? RawLines { get; set; }

	/// <summary>Gets or sets the expression for the character sequences that end a line.</summary>
	/// <value>The expression of the platform, or <see langword="null"/> (the default) for the sequences of the engine. It only applies while <see cref="ReplaceLineEnds"/> is set.</value>
	internal Regex? LineEndExpression { get; set; }

	/// <summary>Gets or sets whether terminal control sequences are removed.</summary>
	/// <value><see langword="false"/> by default.</value>
	internal bool RemoveEscapeSequences { get; set; }

	/// <summary>Gets or sets the expression whose matches are removed before the terminal control sequences are.</summary>
	/// <value>The expression of the platform, or <see langword="null"/> (the default) for none; it only applies while <see cref="RemoveEscapeSequences"/> is set.</value>
	internal Regex? PreStripPattern { get; set; }

	/// <summary>Gets or sets the line break that stands where a control sequence has to leave one.</summary>
	/// <value>The Enter sequence of the session; <c>\n</c> by default.</value>
	internal string EnterSequence { get; set; } = "\n";

	/// <summary>Gets or sets the line separator of the cleaned text.</summary>
	/// <value><c>\n</c> by default.</value>
	internal string OutputNewLine { get; set; } = "\n";

	/// <summary>Gets or sets what the engine needs to assemble a prompt.</summary>
	/// <value>The current base prompt and terminators, or <see langword="null"/> when prompts are not assembled.</value>
	internal PromptAssembly? Assembly { get; set; }

	/// <summary>Gets or sets the recorder that is told every chunk of text the engine takes from the transport.</summary>
	/// <value>The recorder of the transcript of the session, or <see langword="null"/> (the default) for none.</value>
	internal SessionTranscriptRecorder? Transcript { get; set; }

	/// <summary>Gets the number of characters that were read and not yet handed to a caller.</summary>
	/// <value>The length of the retained text.</value>
	internal int RetainedLength => _buffer.Length;

	/// <summary>Gets whether text other than white space was read and not yet handed to a caller.</summary>
	/// <value><see langword="true"/> while a later read can hand out what came earlier.</value>
	internal bool RetainsText => !_buffer.Span.IsWhiteSpace();

	/// <summary>Gets or sets whether a read that fails because a pattern ran out of match time says that repeating it can succeed.</summary>
	/// <value><see langword="true"/> by default; the session turns it off once the operation that runs has written something that the device may act on.</value>
	internal bool PatternTimeoutIsRetriable { get; set; } = true;

	/// <summary>Creates the failure of a pattern that ran out of match time on device output.</summary>
	/// <param name="timeout">The timeout, which becomes the inner exception, so that a caller can tell its own pattern from another.</param>
	/// <returns>The exception, not yet thrown; <see cref="PatternTimeoutIsRetriable"/> decides its <see cref="NetTillerException.IsRetriable"/>.</returns>
	internal DeviceReadException PatternTimeout(RegexMatchTimeoutException timeout) =>
		new("Regular expression evaluation timed out.", timeout) { IsRetriable = PatternTimeoutIsRetriable };

	/// <summary>Takes the failure with which the transport reported that it reached its own output limit during the last read.</summary>
	/// <returns>The failure, or <see langword="null"/> when the last read did not end at the limit of the transport. The failure is handed out once.</returns>
	/// <remarks>A read that reaches the limit of the transport returns <see cref="ReadResult.Truncated"/>, like one that reaches its own; this tells the two apart, so the caller can report the limit that was reached.</remarks>
	internal DeviceOutputLimitExceededException? TakeTransportOverflow()
	{
		DeviceOutputLimitExceededException? overflow = _transportOverflow;
		_transportOverflow = null;
		return overflow;
	}

	/// <summary>Reads until the specification is satisfied.</summary>
	/// <param name="spec">What to wait for, for how long, and how much text to collect.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the text and the reason the read stopped.</returns>
	/// <exception cref="DeviceReadException">The channel was closed by the device before the read was satisfied, or an expression timed out.</exception>
	/// <exception cref="OperationCanceledException">The read was cancelled; the text collected so far stays in the engine.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal async ValueTask<ReadResult> ReadAsync(ReadSpec spec, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(spec);

		_transportOverflow = null;
		try
		{
			return spec.Mode == ReadMode.Quiet
				? await ReadQuietAsync(spec, cancellationToken).ConfigureAwait(false)
				: await ReadPatternAsync(spec, cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceOutputLimitExceededException)
		{
			// Either the text of this read, or the transport itself, reached its limit.
			if (_buffer.Length > spec.MaxLength)
			{
				_buffer.Truncate(spec.MaxLength);
			}

			return new ReadResult { Text = _buffer.Take(_buffer.Length), Truncated = true };
		}
	}

	/// <summary>Reads what is available now, without waiting for more.</summary>
	/// <param name="maxLength">The most characters the new text may grow to while it is completed or expanded.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the text a pattern read left behind, followed by the new text.</returns>
	/// <exception cref="DeviceReadException">The channel was closed by the device and nothing is left to read.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The text grew past <paramref name="maxLength"/> while it was completed or expanded.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal async ValueTask<string> ReadAvailableAsync(int maxLength, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		string chunk = await TakeChunkAsync(maxLength, cancellationToken).ConfigureAwait(false);
		if (chunk.Length == 0 && _buffer.Length == 0 && !_transport.IsAlive)
		{
			throw new DeviceReadException("The channel was closed by the remote device.");
		}

		return _buffer.Length > 0 ? _buffer.Take(_buffer.Length) + chunk : chunk;
	}

	/// <summary>Waits for a time while collecting whatever arrives, so that it is read afterwards.</summary>
	/// <param name="duration">How long to collect.</param>
	/// <param name="maxLength">The most characters that may be collected.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the time is over or the channel closed.</returns>
	/// <exception cref="DeviceOutputLimitExceededException">Thrown when more than <paramref name="maxLength"/> characters arrived during the wait.</exception>
	/// <remarks>The wait is made of reads: a device that floods during it is stopped at the limit, and the time is measured with the clock of the engine.</remarks>
	internal async ValueTask PauseAsync(TimeSpan duration, int maxLength, CancellationToken cancellationToken = default)
	{
		if (duration <= TimeSpan.Zero)
		{
			return;
		}

		long start = _timeProvider.GetTimestamp();
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			string chunk = await TakeChunkAsync(maxLength, cancellationToken).ConfigureAwait(false);
			if (chunk.Length > 0)
			{
				Append(chunk, maxLength);
			}

			TimeSpan remaining = duration - _timeProvider.GetElapsedTime(start);
			if (remaining <= TimeSpan.Zero || !_transport.IsAlive)
			{
				return;
			}

			_ = await WaitAsync(remaining, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Discards the retained text and everything that has arrived and not been read.</summary>
	/// <param name="maxLength">The most characters that may be discarded from the transport; the output limit of the operation.</param>
	/// <param name="cancellationToken">A token to observe between two chunks.</param>
	/// <exception cref="DeviceOutputLimitExceededException">The device keeps sending: more than <paramref name="maxLength"/> characters were discarded and the transport still had more, or the transport reported that it dropped output.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	/// <remarks>
	/// Used before the Enter key of a prompt probe, so that the answer to the probe is not mixed with what came before it. A device that keeps printing would keep the loop going for as long as it prints, so the
	/// text that is discarded is counted like the text of a read, and the loop stops at the limit and between two chunks when the token is cancelled.
	/// </remarks>
	internal void Clear(int maxLength, CancellationToken cancellationToken)
	{
		_buffer.Clear();
		_lineEndTail = _shownForTail = string.Empty;
		long discarded = 0;
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			string chunk = TakeFromTransport();
			if (chunk.Length == 0)
			{
				return;
			}

			discarded += chunk.Length;
			OutputLimit.EnsureWithin(discarded, maxLength, "The output was being discarded to find the prompt.");
		}
	}

	private static int WindowStart(ReadOnlySpan<char> text, int newStart)
	{
		int candidate = Math.Max(0, newStart - WINDOW_LOOKBACK);
		if (candidate == 0)
		{
			return 0;
		}

		int searchFrom = Math.Max(0, candidate - WINDOW_HARD_CAP);
		int lineBreak = text[searchFrom..candidate].LastIndexOf('\n');
		return lineBreak < 0 ? (searchFrom == 0 ? 0 : candidate) : searchFrom + lineBreak + 1;
	}

	private async ValueTask<ReadResult> ReadPatternAsync(ReadSpec spec, CancellationToken cancellationToken)
	{
		long start = _timeProvider.GetTimestamp();
		Compiled[] compiled = Compile(spec.Patterns);
		int newStart = 0;

		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (FindFirst(compiled, newStart) is { } found)
			{
				return await CompleteAsync(spec, compiled, found, start, cancellationToken).ConfigureAwait(false);
			}

			string chunk = await TakeChunkAsync(spec.MaxLength, cancellationToken).ConfigureAwait(false);
			if (chunk.Length > 0)
			{
				newStart = _buffer.Length;
				Append(chunk, spec.MaxLength);
				continue;
			}

			TimeSpan remaining = spec.Timeout - _timeProvider.GetElapsedTime(start);
			if (remaining <= TimeSpan.Zero)
			{
				return TimedOut();
			}

			if (!await WaitAsync(remaining, cancellationToken).ConfigureAwait(false) && !_transport.IsAlive)
			{
				// Whatever arrived together with the close is still read; only an empty channel is an error.
				string last = await TakeChunkAsync(spec.MaxLength, cancellationToken).ConfigureAwait(false);
				if (last.Length == 0)
				{
					throw new DeviceReadException("The channel was closed by the remote device.");
				}

				newStart = _buffer.Length;
				Append(last, spec.MaxLength);
			}
		}
	}

	private async ValueTask<ReadResult> CompleteAsync(ReadSpec spec, Compiled[] compiled, Candidate first, long start, CancellationToken cancellationToken)
	{
		Candidate best = first;
		TimeSpan assembled = TimeSpan.Zero;
		PromptAssembly? assembly = spec.AssemblePrompt ? Assembly : null;
		if (assembly is not null && best.Pattern.Role == ReadPatternRole.Prompt && assembly.IsPromptLine(_buffer.Span[..best.End]) && !assembly.BeginsWithLogMessage(_buffer.Span[best.End..]))
		{
			// The prompt is the whole line: the terminator that is already there belongs to it.
			best = ExtendToLineEnd(best);
		}

		while (best.Pattern.Role != ReadPatternRole.Refusal)
		{
			// The settle time is the one of the pattern that holds the match now: a later match of another pattern brings its own.
			bool incomplete = assembly is not null && best.Pattern.Role == ReadPatternRole.Prompt && assembly.IsIncomplete(_buffer.Span[..best.End]);
			TimeSpan quiet = best.Pattern.Settle ?? spec.Settle;
			if (incomplete)
			{
				quiet = TimeSpanMath.Min(assembly!.PieceWait, assembly.TotalWait - assembled);
			}

			TimeSpan remaining = spec.Timeout - _timeProvider.GetElapsedTime(start);
			if (quiet <= TimeSpan.Zero || remaining <= TimeSpan.Zero)
			{
				break;
			}

			long waitStart = _timeProvider.GetTimestamp();
			bool arrived = await WaitAsync(TimeSpanMath.Min(quiet, remaining), cancellationToken).ConfigureAwait(false);
			if (incomplete)
			{
				assembled += _timeProvider.GetElapsedTime(waitStart);
			}

			if (!arrived)
			{
				break;
			}

			string chunk = await TakeChunkAsync(spec.MaxLength, cancellationToken).ConfigureAwait(false);
			int newStart = _buffer.Length;
			Append(chunk, spec.MaxLength);
			if (incomplete)
			{
				// The next piece of the prompt line belongs to the prompt: the read ends where the line ends, or where the text does.
				best = ExtendToLineEnd(best);
			}

			if (FindLast(compiled, newStart, best.End) is { } later)
			{
				best = later;
			}
		}

		string text = _buffer.Take(best.End);
		return new ReadResult
		{
			Text = text,
			Matched = best.Pattern,
			MatchIndex = best.Start,
			MatchLength = best.End - best.Start,
		};
	}

	private Candidate ExtendToLineEnd(Candidate candidate)
	{
		int lineLength = _buffer.Span[candidate.End..].IndexOf('\n');
		return candidate with { End = lineLength < 0 ? _buffer.Length : candidate.End + lineLength };
	}

	private async ValueTask<ReadResult> ReadQuietAsync(ReadSpec spec, CancellationToken cancellationToken)
	{
		long start = _timeProvider.GetTimestamp();

		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			string chunk = await TakeChunkAsync(spec.MaxLength, cancellationToken).ConfigureAwait(false);
			if (chunk.Length > 0)
			{
				Append(chunk, spec.MaxLength);
				continue;
			}

			TimeSpan remaining = spec.Timeout - _timeProvider.GetElapsedTime(start);
			if (remaining <= TimeSpan.Zero)
			{
				return TimedOut();
			}

			TimeSpan wait = TimeSpanMath.Min(spec.Settle, remaining);
			if (!await WaitAsync(wait, cancellationToken).ConfigureAwait(false))
			{
				if (wait < spec.Settle)
				{
					// The time ran out before a whole quiet period had passed.
					return TimedOut();
				}

				if (_buffer.Length > 0)
				{
					return new ReadResult { Text = _buffer.Take(_buffer.Length) };
				}

				if (!_transport.IsAlive)
				{
					throw new DeviceReadException("The channel was closed by the remote device.");
				}
			}
		}
	}

	private ReadResult TimedOut() => new() { Text = _buffer.Span.ToString(), TimedOut = true };

	private readonly record struct Compiled(Regex Regex, ReadPattern Pattern);

	private readonly record struct Candidate(ReadPattern Pattern, int Start, int End);
}
