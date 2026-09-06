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
internal sealed class SessionContext : DriverContext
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

	/// <summary>Removes the secrets of the session from a text that goes into an exception, and redacts it when the session redacts its output.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text with every secret masked.</returns>
	internal override string Scrub(string? text) => Emit(_secrets.Scrub(text));

	/// <inheritdoc/>
	internal override string ScrubReply(string? output) => EmitReply(_secrets.Scrub(output));

	/// <inheritdoc/>
	internal override string ScrubMatched(string matched, string output, int position)
	{
		ArgumentNullException.ThrowIfNull(matched);
		ArgumentNullException.ThrowIfNull(output);

		if (OutputRedaction is null)
		{
			return _secrets.Scrub(matched);
		}

		// The text that matched can be part of a line, which no rule may recognize on its own, so the whole lines that hold it are given instead, redacted with the lines around them. The position says which occurrence matched.
		if (matched.Length == 0 || position < 0 || position >= output.Length)
		{
			return ConfigRedactor.MASK;
		}

		int first = output.AsSpan(0, position).Count('\n');
		int last = first + matched.AsSpan().TrimEnd('\n').Count('\n');
		string[] lines = EmitReply(_secrets.Scrub(output)).Split('\n');
		return first < lines.Length ? string.Join('\n', lines[first..Math.Min(last + 1, lines.Length)]).TrimEnd('\r', '\n') : ConfigRedactor.MASK;
	}

	/// <summary>Gets device text, or a text made from it, as the session hands it to its caller.</summary>
	/// <param name="text">The text as the device printed it.</param>
	/// <returns><paramref name="text"/> itself when the session does not redact its output, otherwise the redacted text. A redaction that fails masks every line of the text: this never throws, because it runs where the device may already have been changed.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A redaction that fails (a rule of a plugin that throws, a text that never settles) must neither hand out the text nor replace the outcome of the operation, which may already have changed the device: the text is masked instead.")]
	internal string Emit(string text)
	{
		if (OutputRedaction is not { } redaction)
		{
			return text;
		}

		try
		{
			return MaskRewritten(text, redaction.RedactOutput(MaskEchoes(text)));
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return MaskEveryLine(text);
		}
	}

	/// <summary>Gets the text of a reply of the device as the session hands it to its caller.</summary>
	/// <param name="text">The reply, or the part of it that the caller is given.</param>
	/// <returns>As <see cref="Emit"/>; every line masked while the reply before was not given whole (<see cref="ReplyOpen"/>), because its rest can be anywhere in this text, away from what a rule needs to recognize it.</returns>
	internal string EmitReply(string text) => ReplyOpen ? MaskEveryLine(text) : Emit(text);

	/// <summary>Gets the text of a reply that was read to the prompt as the session hands it to its caller, and notes that the device owes nothing more.</summary>
	/// <param name="text">The reply; empty when nothing was read, which changes nothing.</param>
	/// <returns>As <see cref="EmitReply"/>.</returns>
	internal string TakeReply(string text)
	{
		string given = EmitReply(text);
		if (text.Length > 0)
		{
			ReplyOpen = false;
		}

		return given;
	}

	/// <summary>Gets whether the device may still owe the rest of a reply that the caller was not given whole.</summary>
	/// <value>Set by a read that did not end at the prompt, a failed operation and a raw write; never set by a session that does not redact its output.</value>
	internal bool ReplyOpen { get; private set; }

	/// <summary>Notes that the device may still owe the rest of a reply. Does nothing when the session does not redact its output.</summary>
	internal void LeaveReplyOpen() => ReplyOpen |= OutputRedaction is not null;

	/// <summary>Notes that a reply was read to the prompt.</summary>
	internal void CloseReply() => ReplyOpen = false;

	/// <summary>Determines whether a text that was read ends at the prompt of the device.</summary>
	/// <param name="text">The text, as read.</param>
	/// <returns><see langword="true"/> when its last line, which has not ended, is a prompt of the device of this session; <see langword="false"/> when it is not, or the prompt is not known.</returns>
	internal bool EndsAtPrompt(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		string basePrompt = Prompt.Base;
		return basePrompt.Length > 0 && Patterns.Get(Prompt.BaseLinePattern(basePrompt), RegexOptions.None).IsMatch(text[(text.LastIndexOf('\n') + 1)..]);
	}

	/// <summary>Gets the number of sent lines that the session remembers to mask their echo.</summary>
	/// <value>Zero for a session that does not redact its output, and after <see cref="ForgetSentLines"/>.</value>
	internal int RememberedLineCount => _sentLines.Count;

	/// <summary>Remembers, of the lines that are about to be sent for the caller, those that the redaction masks, so that their echo is masked too. Does nothing when the session does not redact its output.</summary>
	/// <param name="lines">The lines, in the order they are sent: a rule that follows the blocks of a configuration sees them as one text.</param>
	/// <exception cref="DeviceUnsupportedException">The lines would make the session remember more than it can; nothing of them is remembered, and the caller sends none of them.</exception>
	/// <remarks>The device echoes a line behind its prompt, where a rule that starts at the start of a line cannot see it. A line is remembered for as long as the session lives, because a later reply can repeat it.</remarks>
	internal void NoteSentLines(IEnumerable<string> lines)
	{
		if (OutputRedaction is not { } redaction)
		{
			return;
		}

		string[] sent = [.. lines];
		string[] redacted = RedactSentLines(redaction, sent);
		Dictionary<string, string> added = new(StringComparer.Ordinal);
		int characters = 0;
		for (int index = 0; index < sent.Length && index < redacted.Length; index++)
		{
			string line = sent[index].Trim();
			string masked = redacted[index].Trim();
			if (line.Length > 0 && !string.Equals(line, masked, StringComparison.Ordinal) && !_sentLines.ContainsKey(line) && added.TryAdd(line, masked))
			{
				characters += line.Length;
			}
		}

		if (_sentLines.Count + added.Count > MAX_REMEMBERED_LINES || _rememberedCharacters + characters > MAX_REMEMBERED_CHARACTERS)
		{
			throw new DeviceUnsupportedException(TOO_MANY_SECRET_LINES_MESSAGE);
		}

		foreach ((string line, string masked) in added)
		{
			_sentLines[line] = masked;
		}

		_rememberedCharacters += characters;
	}

	/// <summary>Forgets the sent lines, which hold secrets, when the session closes.</summary>
	internal void ForgetSentLines()
	{
		_sentLines.Clear();
		_rememberedCharacters = 0;
	}

	// A redaction that fails counts every line as one that holds a secret.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A redaction that fails must not stop the lines from being treated as secrets.")]
	private static string[] RedactSentLines(ConfigRedaction redaction, string[] sent)
	{
		try
		{
			return redaction.RedactOutput(string.Join('\n', sent)).Split('\n');
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return [.. sent.Select(static _ => ConfigRedactor.MASK)];
		}
	}

	// Every line that holds anything becomes the mask; the line ends stay, so that the lines can still be counted.
	private static string MaskEveryLine(string text) =>
		string.Join('\n', text.Split('\n').Select(static line => string.IsNullOrWhiteSpace(line) ? line : MaskedLine(line)));

	private static string MaskedLine(string line) => line.EndsWith('\r') ? ConfigRedactor.MASK + "\r" : ConfigRedactor.MASK;

	// A line of what the device wrote that a terminal would not show the way its text reads is masked wherever a part of it is handed out: a carriage return that ends no line can split a value from the keyword a rule needs, and a sequence that is taken out
	// can hide that the device showed another text. Every part of such a line is masked, and no rule is asked: the raw line, a terminal and the engine can each read it differently.
	private string MaskRewritten(string text, string redacted)
	{
		if (Engine.RawLines is not { Any: true } rawLines)
		{
			return redacted;
		}

		if (rawLines.Overflowed)
		{
			return MaskEveryLine(redacted);
		}

		IReadOnlyList<string> hidden = rawLines.HiddenKeys(_secrets.Scrub);
		string[] given = text.Split('\n');
		string[] lines = redacted.Split('\n');
		for (int index = 0; index < lines.Length && index < given.Length; index++)
		{
			if (RawLineTracker.Shows(hidden, given[index]))
			{
				lines[index] = MaskedLine(lines[index]);
			}
		}

		return string.Join('\n', lines);
	}

	// A line of a reply that ends in a remembered line is the echo of it, behind whatever prompt the device drew. The longest line is tried first, because it can hold a secret more than a shorter one that it ends in.
	// A line that ends in one only once its control characters are taken out is masked whole.
	private string MaskEchoes(string text)
	{
		if (_sentLines.Count == 0)
		{
			return text;
		}

		Regex? message = LogMessageAtStart;
		string[] lines = text.Split('\n');
		for (int index = 0; index < lines.Length; index++)
		{
			string content = lines[index].TrimEnd(' ', '\t', '\r');
			bool found = false;
			foreach ((string sent, string masked) in _sentLines)
			{
				// A log message of the device can follow the echo on its line.
				int at = content.LastIndexOf(sent, StringComparison.Ordinal);
				if (at >= 0 && (at + sent.Length == content.Length || message?.IsMatch(content.AsSpan(at + sent.Length)) is true))
				{
					lines[index] = string.Concat(content.AsSpan(0, at), masked, lines[index].AsSpan(at + sent.Length));
					found = true;
					break;
				}
			}

			if (!found && TerminalForms.HoldsControls(content) && ShowsSentLine(content))
			{
				lines[index] = MaskedLine(lines[index]);
			}
		}

		return string.Join('\n', lines);
	}

	private bool ShowsSentLine(string content)
	{
		string[] shown = [TerminalForms.Stripped(content).TrimEnd(), TerminalForms.Erased(content).TrimEnd(), TerminalForms.Overstruck(content).TrimEnd()];
		return _sentLines.Keys.Any(sent => shown.Any(form => form.EndsWith(sent, StringComparison.Ordinal)));
	}

	/// <summary>Gets the tail of a text that fits in an exception, with the secrets masked.</summary>
	/// <param name="text">The text.</param>
	/// <returns>At most <c>8192</c> of the last characters, scrubbed. A session that redacts its output redacts the whole text before it cuts it, and masks a last line that had not ended.</returns>
	/// <remarks>
	/// The text is scrubbed before it is cut, so a secret that the cut would split is masked whole and its end is not left behind. Only the end of the text is scrubbed (the whole of it can be many megabytes):
	/// the part that is looked at starts as far in front of the cut as the longest secret is long, which holds every secret that reaches the part that is kept. A secret that began in front of that part shows
	/// only its end at the front of the scrubbed text, where nothing can recognise it, so as many characters as that end can be long are dropped from the front.
	/// </remarks>
	internal string Tail(string text)
	{
		if (OutputRedaction is not null)
		{
			// Redacted before it is cut, so a cut never leaves the end of a secret behind; a last line that had not ended can hold a part of a secret that no rule recognizes yet.
			string redacted = EmitReply(_secrets.Scrub(text));
			int unended = redacted.LastIndexOf('\n') + 1;
			if (unended < redacted.Length)
			{
				redacted = string.Concat(redacted.AsSpan(0, unended), ConfigRedactor.MASK);
			}

			return redacted.Length > MAX_PARTIAL_OUTPUT_CHARS ? redacted[^MAX_PARTIAL_OUTPUT_CHARS..] : redacted;
		}

		if (text.Length <= MAX_PARTIAL_OUTPUT_CHARS)
		{
			return Scrub(text);
		}

		int reach = _secrets.LongestLength;
		int start = Math.Max(0, text.Length - MAX_PARTIAL_OUTPUT_CHARS - reach);
		string scrubbed = Scrub(text[start..]);
		if (start > 0 && reach > 1)
		{
			scrubbed = scrubbed[Math.Min(scrubbed.Length, reach - 1)..];
		}

		return scrubbed.Length > MAX_PARTIAL_OUTPUT_CHARS ? scrubbed[^MAX_PARTIAL_OUTPUT_CHARS..] : scrubbed;
	}

	// A log message of the platform at the start of a text, or null for a platform that names none.
	private Regex? LogMessageAtStart => Descriptor.Prompt.LogMessagePattern is { } message ? Patterns.Get($@"\A[ \t]*(?:{message})", RegexOptions.None) : null;

	/// <summary>Gets the echo of a line without the log messages the device printed into it.</summary>
	/// <param name="echo">The echo as it was read.</param>
	/// <param name="line">The line that was written, without white space around it.</param>
	/// <returns><paramref name="line"/> when the echo holds a message, otherwise <paramref name="echo"/>.</returns>
	internal string EchoWithoutLogMessages(string echo, string line) =>
		Descriptor.Prompt.LogMessagePattern is { } message && Patterns.Get(message, RegexOptions.None).IsMatch(echo) ? line : echo;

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

	/// <inheritdoc/>
	public override async ValueTask<DriverReadResult> ReadUntilAsync(DriverRead request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		IReadOnlyList<string> problems = request.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException("The read request is not valid: " + string.Join(' ', problems), nameof(request));
		}

		List<ReadPattern> patterns = [.. request.Patterns];
		if (request.EndsAtPrompt)
		{
			patterns.Add(new ReadPattern { Pattern = PromptPattern, Options = Descriptor.Prompt.PatternOptions, Role = ReadPatternRole.Prompt });
		}

		TimeSpan timeout = ResolveTimeout(request.Timeout ?? _options.ReadTimeout);
		TimeSpan settle = request.Settle ?? DefaultSettle;
		ReadSpec spec = new()
		{
			Patterns = patterns,
			Timeout = timeout,
			Settle = settle > timeout ? timeout : settle,
			MaxLength = Limit,
			AssemblePrompt = patterns.Exists(static pattern => pattern.Role == ReadPatternRole.Prompt),
		};

		ReadResult result = await ReadAsync(spec, cancellationToken).ConfigureAwait(false);
		if (result.TimedOut && request.ThrowOnTimeout)
		{
			throw TimeoutOf(result.Text, timeout);
		}

		return new DriverReadResult { Text = result.Text, Matched = result.Matched, MatchStart = MatchStartOf(result), Truncated = result.Truncated, TimedOut = result.TimedOut };
	}

	/// <inheritdoc/>
	public override async ValueTask<PlatformMode> ProbePromptAsync(CancellationToken cancellationToken = default)
	{
		await FindPromptAsync(clear: true, rebase: false, cancellationToken).ConfigureAwait(false);
		return Prompt.Mode;
	}

	/// <inheritdoc/>
	public override async ValueTask<PlatformMode> RebasePromptAsync(CancellationToken cancellationToken = default)
	{
		await FindPromptAsync(clear: true, rebase: true, cancellationToken).ConfigureAwait(false);
		return Prompt.Mode;
	}

	/// <summary>Finds the prompt the device shows now, by sending Enter and reading up to a prompt.</summary>
	/// <param name="clear">Whether output that nobody read is discarded first, so that a prompt left over from earlier cannot answer for the device.</param>
	/// <param name="rebase">Whether the base prompt is learned from the prompt that is found.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that returns the current prompt.</returns>
	/// <exception cref="DevicePromptNotFoundException">No prompt came within the read timeout of the connection. The message holds no device text.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit before a prompt, or more than the limit of the connection waited to be discarded.</exception>
	internal async ValueTask<string> FindPromptAsync(bool clear, bool rebase, CancellationToken cancellationToken)
	{
		if (clear)
		{
			// The limit of the connection, not the one of the operation: what is discarded is no output of the operation.
			Engine.Clear(_options.MaxBufferedOutputLength, cancellationToken);
		}

		await SendAsync(EnterSequence, WriteOrigin.Engine, cancellationToken).ConfigureAwait(false);

		TimeSpan timeout = ResolveTimeout(_options.ReadTimeout);
		ReadResult result = await ReadAsync(
			new ReadSpec
			{
				Patterns = [new ReadPattern { Pattern = PromptPattern, Options = Descriptor.Prompt.PatternOptions, Role = ReadPatternRole.Prompt }],
				Timeout = timeout,
				Settle = TimeSpanMath.Min(DefaultSettle, timeout),
				MaxLength = Limit,
				AssemblePrompt = true,
			},
			cancellationToken).ConfigureAwait(false);

		if (result.Truncated)
		{
			throw LimitExceeded();
		}

		if (result.TimedOut)
		{
			throw new DevicePromptNotFoundException("What the device sent after Enter held no prompt that the platform's rules recognise.");
		}

		if (rebase)
		{
			Prompt.Rebase(PromptTextOf(result));
			UpdateAssembly();
		}

		return Prompt.Current;
	}

	/// <summary>Creates the exception for a read that reached an output limit.</summary>
	/// <param name="note">A sentence appended to the message, or <see langword="null"/> for none.</param>
	/// <returns>The exception, not yet thrown. When the read ended because the transport reached its own limit (the one of the connection, which can be lower than the one of the operation), it carries the message and
	/// the limit of the transport, which also says that output was discarded; otherwise it names the limit of the operation.</returns>
	internal override DeviceOutputLimitExceededException LimitExceeded(string? note = null)
	{
		DeviceOutputLimitExceededException? overflow = Engine.TakeTransportOverflow();
		if (overflow is null)
		{
			return OutputLimit.Exceeded(Limit, note);
		}

		return new DeviceOutputLimitExceededException(string.IsNullOrEmpty(note) ? overflow.Message : $"{overflow.Message} {note}", overflow)
		{
			Limit = overflow.Limit > 0 ? overflow.Limit : Limit,
		};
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

	private void ObservePrompt(ReadResult result) => Prompt.Observe(PromptTextOf(result));

	// Whether a read ended at the whole prompt as the platform draws it, so that the mode was read from what a probe would read: the read ended at the prompt pattern of the platform, or that pattern,
	// tried on the end of the text from the line above, starts on the line the read ended at. A platform that shows the mode in a line above the prompt line (a context line) fails the second test after a
	// read that ended at the prompt line alone.
	private bool IsWholePrompt(ReadResult result, ReadPattern matched)
	{
		if (string.Equals(matched.Pattern, PromptPattern, StringComparison.Ordinal) && matched.Options == Descriptor.Prompt.PatternOptions)
		{
			return true;
		}

		string text = result.Text;
		int lineStart = LineStartOf(result);
		if (lineStart == 0)
		{
			// The line above, if the platform draws one, came with an earlier read: it cannot be checked.
			return false;
		}

		int above = lineStart >= 2 ? text.LastIndexOf('\n', lineStart - 2) + 1 : 0;
		string tail = text[above..];
		Match match = Patterns.Get(PromptPattern, Descriptor.Prompt.PatternOptions).Match(tail);
		return match.Success && (match.Index == 0 ? 0 : tail.LastIndexOf('\n', match.Index - 1) + 1) == lineStart - above;
	}

	private static string PromptTextOf(ReadResult result) => result.Text[LineStartOf(result)..];

	// Where the matched text starts; for a prompt, where its first line starts: a terminator pattern matches "$ " of "user@host:~$ ", and the prompt is the whole line.
	private static int MatchStartOf(ReadResult result) =>
		result.Matched is null ? 0 : result.Matched.Role == ReadPatternRole.Prompt ? LineStartOf(result) : Math.Min(result.MatchIndex, result.Text.Length);

	private static int LineStartOf(ReadResult result)
	{
		string text = result.Text;
		int index = Math.Min(result.MatchIndex, text.Length);
		return index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1;
	}
}
