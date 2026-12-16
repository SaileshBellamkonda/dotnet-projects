// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The engine's <see cref="DriverContext"/>: what a driver hook can do to a session, bound to the transport, the read engine, the secrets, and the prompt of one session.
/// </summary>
/// <remarks>
/// <para>
/// Every write is one transport write per logical line. A secret is typed from the <see cref="SecretSet"/> of the session, so the hook names it and never sees the text. Every read goes through the
/// <see cref="ReadEngine"/>, with the output limit and the time budget applied, and the exceptions it raises never carry device text except in <see cref="DeviceReadTimeoutException.PartialOutput"/>,
/// which is scrubbed. A hook cannot reach the transport or the buffer, so it cannot bypass any of this.
/// </para>
/// </remarks>
internal sealed partial class SessionContext : DriverContext
{
	// Output carried by a read timeout exception is capped, like the output of any other exception.
	private const int MAX_PARTIAL_OUTPUT_CHARS = 8192;

	/// <summary>The most sent lines that a session remembers to mask their echo.</summary>
	internal const int MAX_REMEMBERED_LINES = 1024;

	/// <summary>The most characters of sent lines that a session remembers to mask their echo.</summary>
	internal const int MAX_REMEMBERED_CHARACTERS = 262144;

	/// <summary>The message of the refusal of lines that the session can no longer remember; nothing of the lines is part of it.</summary>
	internal const string TOO_MANY_SECRET_LINES_MESSAGE =
		"The session already remembers as many sent lines that hold a secret as it can mask in later replies, so nothing was sent. Open a new session, or send fewer lines at once.";

	// A read timeout of zero means "without a limit"; a year is as good as that, and keeps the arithmetic of the time budget in range.
	private static readonly TimeSpan _noLimit = TimeSpan.FromDays(365);

	private readonly IDeviceTransport _transport;

	private readonly DeviceConnectionOptions _options;

	private readonly SecretSet _secrets;

	private readonly SessionStateMachine? _state;

	// The time of the last read when it ended at a prompt and nothing was written or read after it; null otherwise.
	private long? _promptReadAt;

	private bool _watchesChanges;

	// Set once a read of the session failed, ran out of time, or reached the output limit: from then on no prompt is taken for the place the session is at.
	private bool _readFailed;

	// Set once the shell was given up: it may wait for a secret, so nothing more is written to it.
	private bool _shellAbandoned;

	// Set once the pattern cache of the session holds the shared expressions of the expired-password markers.
	private bool _markersSeeded;

	// The sent lines that the redaction masks, with what it makes of them; the longest first. Empty unless the session redacts its output.
	private readonly SortedDictionary<string, string> _sentLines = new(Comparer<string>.Create(static (left, right) => left.Length != right.Length ? right.Length.CompareTo(left.Length) : string.CompareOrdinal(left, right)));

	private int _rememberedCharacters;

	private ConfigRedaction? _outputRedaction;

	/// <summary>Initializes a new instance of the <see cref="SessionContext"/> class.</summary>
	/// <param name="transport">The transport of the session.</param>
	/// <param name="options">The connection options of the session.</param>
	/// <param name="descriptor">The description of the platform.</param>
	/// <param name="secrets">The secrets of the session.</param>
	/// <param name="patterns">The pattern cache of the session.</param>
	/// <param name="state">The state machine of the session, which says whether the engine still vouches for the shell; <see langword="null"/> when the context has no session around it.</param>
	internal SessionContext(IDeviceTransport transport, DeviceConnectionOptions options, PlatformDescriptor descriptor, SecretSet secrets, PatternCache patterns, SessionStateMachine? state = null)
	{
		ArgumentNullException.ThrowIfNull(transport);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentNullException.ThrowIfNull(secrets);
		ArgumentNullException.ThrowIfNull(patterns);

		_transport = transport;
		_options = options;
		_secrets = secrets;
		_state = state;
		Descriptor = descriptor;
		TimeProvider = options.TimeProvider ?? TimeProvider.System;
		Logger = options.Logger ?? NullLogger.Instance;
		Prompt = new PromptState(descriptor, patterns);
		Patterns = patterns;
		Engine = new ReadEngine(transport, TimeProvider, patterns)
		{
			ReplaceLineEnds = options.NormalizeLineEndings,
			RemoveEscapeSequences = descriptor.Terminal.RemovesEscapeSequences,
			PreStripPattern = descriptor.Terminal.PreStripPattern is { } unwanted ? patterns.Get(unwanted, RegexOptions.None) : null,
			LineEndExpression = descriptor.Terminal.LinefeedPattern is { } linefeeds ? patterns.Get(linefeeds, RegexOptions.None) : null,
			OutputNewLine = OutputNewLine,
		};
		Engine.EnterSequence = EnterSequence;
		OutputRedaction = options.OutputRedaction;
		DefaultSettle = descriptor.Timing.SetupSettle;
		Limit = options.MaxBufferedOutputLength;
		PromptPattern = PromptState.PatternOf(descriptor.Prompt);
	}

	/// <summary>Gets or sets the redaction of the device text that the session hands to its caller.</summary>
	/// <value>The redaction, or <see langword="null"/> when the text is handed over as the device printed it, which is also how the engine reads it whatever the value.</value>
	internal ConfigRedaction? OutputRedaction
	{
		get => _outputRedaction;
		set
		{
			_outputRedaction = value;
			if (value is not null)
			{
				Engine.RawLines ??= new RawLineTracker();
			}
		}
	}

	/// <inheritdoc/>
	public override PlatformDescriptor Descriptor { get; }

	/// <inheritdoc/>
	public override TimeProvider TimeProvider { get; }

	/// <inheritdoc/>
	public override ILogger Logger { get; }

	/// <inheritdoc/>
	public override string CurrentPrompt => Prompt.Current;

	/// <inheritdoc/>
	public override PlatformMode Mode => Prompt.Mode;

	/// <inheritdoc/>
	public override bool VerifiesEcho => _options.VerifyCommandEchoOverride ?? true;

	/// <inheritdoc/>
	public override bool ShellStateKnown => _state is null || !_state.IsPoisoned;

	/// <inheritdoc/>
	internal override bool PromptIsCurrent =>
		_promptReadAt is { } readAt
		&& !_readFailed
		&& ShellStateKnown
		&& Engine.RetainedLength == 0
		&& TimeProvider.GetElapsedTime(readAt) < Descriptor.Timing.ModeCheckSettle;

	/// <inheritdoc/>
	internal override TimeSpan ReadSettle => DefaultSettle;

	/// <inheritdoc/>
	public override string? Username => string.IsNullOrEmpty(_options.Username) ? null : _options.Username;

	/// <inheritdoc/>
	public override bool HasPrivilegedModeSecret => _secrets.Has(DriverSecret.PrivilegedModeSecret);

	/// <inheritdoc/>
	public override string PromptBlock => Prompt.Block;

	/// <inheritdoc/>
	public override string BasePrompt => Prompt.Base;

	/// <inheritdoc/>
	public override PlatformMode InitialMode => StartMode;

	/// <summary>Gets the read engine of the session.</summary>
	/// <value>The engine that owns the text the device has sent.</value>
	internal ReadEngine Engine { get; }

	/// <summary>Gets or sets the recorder of the transcript of the session.</summary>
	/// <value>The recorder, or <see langword="null"/> when the session has no transcript. The session sets it before the first byte is exchanged; the read engine records what it reads, and the writes of this context are recorded here.</value>
	internal SessionTranscriptRecorder? Transcript
	{
		get => Engine.Transcript;
		set => Engine.Transcript = value;
	}

	/// <summary>Gets or sets an observer of the writes of the session, which sees the origin of each one.</summary>
	/// <value>
	/// The observer, or <see langword="null"/> (the default) for none. It is called, before the text is written, with the origin and the text of every write. A secret that is typed is reported by its terminator only, as the
	/// transcript records it, never by its text. Tests set it to see whose text each write carries; no code of the engine sets it.
	/// </value>
	internal Action<WriteOrigin, string>? OriginProbe { get; set; }

	/// <summary>Gets what the session knows about the prompt.</summary>
	/// <value>The prompt state.</value>
	internal PromptState Prompt { get; }

	/// <summary>Gets the pattern cache of the session.</summary>
	/// <value>The cache that compiles every pattern of the session.</value>
	internal PatternCache Patterns { get; }

	/// <summary>Gets the pattern text that finds a prompt of the platform at the end of a text.</summary>
	/// <value>The pattern of the descriptor, or one built from its terminators.</value>
	internal string PromptPattern { get; }

	/// <summary>Gets or sets the settle time a read uses when the request does not name one.</summary>
	/// <value>The setup settle while the session prepares, the mode-check settle while it changes modes, the command settle for commands.</value>
	internal TimeSpan DefaultSettle { get; set; }

	/// <summary>Gets or sets the output limit of the operation that is running.</summary>
	/// <value>The most characters one read collects; the connection's limit unless a command asked for another.</value>
	internal int Limit { get; set; }

	/// <summary>Gets or sets whether the reads of the session watch for the questions of an expired password (<see cref="ExpiredPasswordMarkers"/>).</summary>
	/// <value>
	/// <see langword="false"/> by default. The session sets it while it opens a shell; it ends by itself with the first read that ends at a prompt, so a command that prints the same words later is plain output.
	/// A read that finds a marker fails with a <see cref="DeviceAuthenticationException"/> before it returns, and nothing is written.
	/// </value>
	internal bool ScansForExpiredPassword { get; set; }

	/// <summary>Gets or sets the mode the session was in when it became ready.</summary>
	/// <value>The mode of the first prompt; <see cref="PlatformMode.Unknown"/> before that.</value>
	internal PlatformMode StartMode { get; set; } = PlatformMode.Unknown;

	/// <summary>Gets the sequence written for the Enter key.</summary>
	/// <value>The connection's override, or the platform's sequence. The same sequence is written whatever the transport
	/// is; a transport that ends a line differently on the wire (the Telnet transport writes a carriage return and a line
	/// feed for a line feed) does that itself. The read engine expands the next-line and insert-line sequences of the
	/// terminal to this sequence too, so the text of a session reads the same whatever the transport is.</value>
	internal string EnterSequence => _options.EnterSequence ?? Descriptor.Terminal.EnterSequence;

	/// <summary>Gets the line separator of normalized output.</summary>
	/// <value>The connection's override, or a line feed.</value>
	internal string OutputNewLine => _options.OutputNewLine;

	/// <summary>Applies the connection's read timeout override to a timeout.</summary>
	/// <param name="timeout">The timeout the caller wants; zero means without a limit.</param>
	/// <returns>The override when the connection sets one, otherwise the timeout; a year for "without a limit".</returns>
	internal TimeSpan ResolveTimeout(TimeSpan timeout)
	{
		TimeSpan resolved = _options.ReadTimeoutOverride is { } overridden && overridden > TimeSpan.Zero ? overridden : timeout;
		return resolved > TimeSpan.Zero ? resolved : _noLimit;
	}

	/// <inheritdoc/>
	internal override Regex Pattern(string pattern, RegexOptions options) => Patterns.Get(pattern, options);

	/// <summary>Tells the read engine the base prompt it may assemble a prompt from.</summary>
	internal void UpdateAssembly() =>
		Engine.Assembly = Prompt.Base.Length == 0
			? null
			: new PromptAssembly(Prompt.Base, Descriptor.Prompt.Terminators, Descriptor.Timing.PromptPieceWait, Descriptor.Timing.PromptTotalWait, LogMessageAtStart);

	/// <summary>Writes the text of a command to the transport as it is.</summary>
	/// <param name="text">The text, already normalized.</param>
	/// <param name="origin">Whose text it is. Every caller names it: there is no default, so a write path cannot be added without deciding it.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the text was written.</returns>
	internal ValueTask WriteRawAsync(string text, WriteOrigin origin, CancellationToken cancellationToken) => SendAsync(text, origin, cancellationToken);

	/// <summary>Reads with a specification and updates the prompt state when the read ended at a prompt.</summary>
	/// <param name="spec">The specification.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The result of the read.</returns>
	/// <exception cref="DeviceAuthenticationException">The session is opening a shell (<see cref="ScansForExpiredPassword"/>) and the device ended its output with the question of an expired password; nothing was written for it.</exception>
	internal async ValueTask<ReadResult> ReadAsync(ReadSpec spec, CancellationToken cancellationToken)
	{
		ForgetPrompt();

		// The markers are refusals, so they end the read at once; each matches only a text that ends in the question, so a prompt at the end of the text wins (see ExpiredPasswordMarkers).
		bool scanning = ScansForExpiredPassword && spec.Mode == ReadMode.Pattern;
		if (scanning && !_markersSeeded)
		{
			ExpiredPasswordMarkers.Seed(Patterns);
			_markersSeeded = true;
		}

		ReadResult result;
		try
		{
			result = await Engine.ReadAsync(scanning ? spec with { Patterns = [.. spec.Patterns, .. ExpiredPasswordMarkers.Patterns] } : spec, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception)
		{
			_readFailed = true;
			throw;
		}

		_readFailed |= result.Truncated || result.TimedOut;
		if (scanning && result.Matched is { } found && ExpiredPasswordMarkers.IsMarker(found))
		{
			_readFailed = true;
			throw ExpiredPasswordMarkers.Failure();
		}

		if (!result.Truncated && !result.TimedOut && result.Matched is { Role: ReadPatternRole.Prompt } matched)
		{
			ScansForExpiredPassword = false;
			ObservePrompt(result);
			if (IsWholePrompt(result, matched))
			{
				_promptReadAt = TimeProvider.GetTimestamp();
			}
		}

		return result;
	}

	/// <summary>Forgets the prompt the last read ended at: something was written, read past it, or failed since, so it no longer shows where the session is.</summary>
	internal void ForgetPrompt() => _promptReadAt = null;

	/// <summary>Gets whether the operation that runs has sent something that changes the device (a configuration line, a commit, a save, a raw write, a command of a file transfer that changes the device).</summary>
	/// <value><see langword="true"/> from the first such write on; the session then marks every failure of the operation as not retriable.</value>
	internal bool ChangeSent { get; private set; }

	/// <summary>Gets whether a raw write was handed to the channel since the last operation began.</summary>
	/// <value><see langword="true"/> from a raw write until the next operation; a raw read in between is part of that exchange.</value>
	internal bool RawWritten { get; private set; }

	/// <summary>Forgets what an earlier operation wrote: until this one writes something that the device may act on, a read that fails on a pattern can be repeated.</summary>
	internal void ForgetWrites()
	{
		_watchesChanges = false;
		ChangeSent = false;
		RawWritten = false;
		Engine.PatternTimeoutIsRetriable = true;
	}

	/// <summary>Counts every write from now on that holds more than white space (not the Enter that finds a prompt) as one that changes the device.</summary>
	/// <remarks>The operation calls it where what follows can change the device and the engine does not know which of the
	/// writes does it: a save, a driver operation, a commit that a driver of the host writes itself, the file commands that
	/// change the device. Entering a mode or finding a prompt before that does not count.</remarks>
	internal void WatchChanges() => _watchesChanges = true;

	/// <summary>Notes that the write that follows changes the device, whatever text it holds: a configuration line, a commit line, a raw write.</summary>
	internal void NoteChange()
	{
		ChangeSent = true;
		Engine.PatternTimeoutIsRetriable = false;
	}

	/// <summary>Notes a raw write: whatever it holds may change the device, and so may what a raw read finds after it.</summary>
	internal void NoteRawWrite()
	{
		NoteChange();
		RawWritten = true;
	}

	/// <summary>Stops counting writes while the engine writes what only leads to a change (the mode of a commit or of a save), and says whether writes were counted before.</summary>
	/// <returns>Whether writes were counted, for <see cref="ResumeWatching"/>.</returns>
	/// <remarks>What was already sent stays counted.</remarks>
	internal bool PauseWatching()
	{
		bool watched = _watchesChanges;
		_watchesChanges = false;
		return watched;
	}

	/// <summary>Counts again what <see cref="PauseWatching"/> stopped counting.</summary>
	/// <param name="watched">What <see cref="PauseWatching"/> returned.</param>
	internal void ResumeWatching(bool watched) => _watchesChanges |= watched;

	/// <summary>Creates the exception for a read that ran out of time.</summary>
	/// <param name="partial">The text collected, which is scrubbed and shortened here.</param>
	/// <param name="timeout">The time budget that ran out.</param>
	/// <param name="message">The message, which must not contain device text; <see langword="null"/> for the standard one.</param>
	/// <returns>The exception, not yet thrown.</returns>
	internal DeviceReadTimeoutException TimeoutOf(string partial, TimeSpan timeout, string? message = null) =>
		new(message ?? $"{timeout.TotalSeconds:0.###} seconds went by without any of the texts the read waited for turning up; DeviceConnectionOptions.ReadTimeoutOverride, when set, fixes that wait for every read of the connection.")
		{
			PartialOutput = Tail(partial),
		};

	/// <inheritdoc/>
	public override ValueTask WriteLineAsync(string line, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(line);
		CommandText.ThrowIfNotSingleLine(line, nameof(line));

		return SendAsync(line.TrimEnd() + EnterSequence, WriteOrigin.Engine, cancellationToken);
	}

	/// <inheritdoc/>
	public override ValueTask WriteAsync(string text, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(text);

		return SendAsync(text, WriteOrigin.Engine, cancellationToken);
	}

	/// <inheritdoc/>
	public override ValueTask WriteSecretAsync(DriverSecret secret, CancellationToken cancellationToken = default) =>
		SendSecretAsync(secret, EnterSequence, cancellationToken);

	/// <inheritdoc/>
	internal override void AbandonShell()
	{
		_shellAbandoned = true;
		_ = _state?.Poison();
	}

	/// <summary>Determines whether the session has a secret of a kind.</summary>
	/// <param name="secret">The kind.</param>
	/// <returns><see langword="true"/> when a non-empty secret of that kind was configured; the text is never exposed.</returns>
	internal bool Has(DriverSecret secret) => _secrets.Has(secret);

	/// <inheritdoc/>
	internal override ValueTask WriteSecretAsync(DriverSecret secret, string terminator, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(terminator);

		return SendSecretAsync(secret, terminator, cancellationToken);
	}

	// Every write of the session ends here, so that the transcript sees exactly what the device was sent. The text is recorded after it was written: the transcript lists what the device received.
	// A write makes the prompt read before it a thing of the past. The origin is told to the observer, if there is one, before the text goes out.
	private ValueTask SendAsync(string text, WriteOrigin origin, CancellationToken cancellationToken)
	{
		ThrowIfShellAbandoned();
		ForgetPrompt();

		// Decided before the write: a write that fails may have reached the device.
		if (_watchesChanges && !string.IsNullOrWhiteSpace(text))
		{
			NoteChange();
		}

		OriginProbe?.Invoke(origin, text);
		return Transcript is null ? _transport.WriteAsync(text, cancellationToken) : SendRecordedAsync(text, cancellationToken);
	}

	private async ValueTask SendRecordedAsync(string text, CancellationToken cancellationToken)
	{
		await _transport.WriteAsync(text, cancellationToken).ConfigureAwait(false);
		await Transcript!.WriteAsync(text).ConfigureAwait(false);
	}

	private void ThrowIfShellAbandoned()
	{
		if (_shellAbandoned)
		{
			throw new DeviceConnectionException("Nothing more is written on this session, because the device may still be waiting for a secret. Open a new session.");
		}
	}

	// A typed secret is recorded as the mask, not scrubbed: a secret too short to be masked in running text must not reach the transcript when it is typed on purpose.
	private ValueTask SendSecretAsync(DriverSecret secret, string terminator, CancellationToken cancellationToken)
	{
		ThrowIfShellAbandoned();
		ForgetPrompt();
		string text = _secrets.TextToType(secret, terminator);

		// A typed secret is the engine's own text, and the observer is told its terminator only, never the secret.
		OriginProbe?.Invoke(WriteOrigin.Engine, terminator);
		return Transcript is null ? _transport.WriteAsync(text, cancellationToken) : SendSecretRecordedAsync(text, terminator, cancellationToken);
	}

	private async ValueTask SendSecretRecordedAsync(string text, string terminator, CancellationToken cancellationToken)
	{
		await _transport.WriteAsync(text, cancellationToken).ConfigureAwait(false);
		await Transcript!.WriteSecretAsync(terminator).ConfigureAwait(false);
	}
}
