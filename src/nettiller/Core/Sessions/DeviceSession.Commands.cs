// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
	/// <summary>Sends one command and returns its output.</summary>
	/// <param name="command">The command line, without a line terminator.</param>
	/// <param name="options">Optional command options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the command result: the output with the echo of the command and the trailing prompt removed unless the options keep them.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="command"/> is empty, or holds a line break or a control character; nothing was sent.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the command (see
	/// <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent, and the shell state is still known.
	/// <see cref="NetTillerException.DeviceStateImpact"/> is <see cref="DeviceStateImpact.None"/> when no command of the
	/// caller was sent on this session before, and <see cref="DeviceStateImpact.Unknown"/> when one was, because the
	/// session cannot tell whether it changed the device.</exception>
	/// <exception cref="DeviceReadTimeoutException">The echo or the end of the output did not arrive within the read timeout.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit before the end of the output was detected.</exception>
	/// <exception cref="DeviceReadException">The reply stopped where the device waits for input instead of at its prompt
	/// (see the remarks); the exception is not retriable and the shell is at its prompt again. Or a read failed: the
	/// channel closed, or a pattern ran out of match time (the inner exception is then the
	/// <see cref="RegexMatchTimeoutException"/>), which is not retriable once the command was written, because the device
	/// may have run it.</exception>
	/// <remarks>
	/// <para>
	/// On a session whose output is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>) the output, the prompt and
	/// the parsed records are those of the redacted text, while the session decides on the text as the device printed it. A
	/// reply that did not reach the prompt makes the next reply of the session masked whole.
	/// </para>
	/// <para>
	/// The command can be any command, so from its write on no failure of the call is retriable (<see cref="NetTillerException.IsRetriable"/>), a read that timed out or a closed channel included: the device may have run it. A failure before that, while
	/// the prompt is found, keeps the retriability of its type. So does every failure of a command that the caller declares as only reading (<see cref="CommandOptions.Intent"/>), and of a configuration retrieval, which says that itself.
	/// </para>
	/// <para>
	/// A platform whose device stops and waits for input in the middle of a reply describes it (<see cref="PromptSpec.ArgumentQuestionPattern"/>, <see cref="PromptSpec.PagerPattern"/>), and the read then ends there too, unless the caller
	/// names the end of the reply (<see cref="CommandOptions.ReplyEndPattern"/>). The session answers in the one way that ends the command (the interrupt sequence for a question, the quit key for a pager), reads to the prompt,
	/// and throws a <see cref="DeviceReadException"/>: the output a pager cut short is never returned as if it were complete, and no other line is written while the device waits. Where the question asks for a confirmation
	/// (<see cref="PromptSpec.ArgumentQuestionAsksConfirmation"/>) the message quotes it and the impact on the device is <see cref="DeviceStateImpact.Unknown"/>.
	/// </para>
	/// <para>
	/// A reply that holds one of the texts of <see cref="CommandOptions.FailedWhenContains"/> is returned, not thrown: the result has <see cref="CommandResult.Failed"/> set and <see cref="CommandResult.FailureMatch"/> names the text.
	/// <see cref="CommandResult.StartedAt"/> and <see cref="CommandResult.FinishedAt"/> are read from the time provider of the session.
	/// </para>
	/// <para>
	/// With <see cref="CommandOptions.DryRun"/> the command is checked and shown to the write gate as for a send, and the call then returns before anything is written: no Enter, no command, no read. The result is the planned one
	/// (<see cref="CommandResult.IsDryRun"/>, <see cref="CommandResult.PlannedText"/>), and the state of the shell is unchanged.
	/// </para>
	/// <para>
	/// With <see cref="CommandOptions.ParseOutput"/> the token also reaches the output parser, after the whole reply was read. A cancellation while the reply is parsed ends the call with <see cref="OperationCanceledException"/> and leaves
	/// the shell at its prompt, so the session stays usable.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public Task<CommandResult> SendCommandAsync(string command, CommandOptions? options = null, CancellationToken cancellationToken = default) =>
		RunCommandAsync(command, options, WriteOrigin.Caller, cancellationToken);

	/// <summary>Sends one command that the engine chose itself and returns its output.</summary>
	/// <param name="command">The command line, without a line terminator.</param>
	/// <param name="options">Optional command options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the command result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="command"/> is empty, or holds a line break or a control character; nothing was sent.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <remarks>
	/// This is <see cref="SendCommandAsync"/> for a command that no caller of the session chose: the commands a file transfer runs on the device. The command runs exactly as it does there; only its origin differs, so
	/// it is the engine's text and not the caller's. This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	internal Task<CommandResult> SendEngineCommandAsync(string command, CommandOptions? options, CancellationToken cancellationToken) =>
		RunCommandAsync(command, options, WriteOrigin.Engine, cancellationToken);

	private Task<CommandResult> RunCommandAsync(string command, CommandOptions? options, WriteOrigin origin, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(command);
		ThrowIfDisposed();
		ValidateBeforeSending(() => CommandText.ThrowIfNotSingleLine(command, nameof(command)));

		CommandOptions effective = options ?? new CommandOptions();
		// The text of a command that the engine sends for its own use is the engine's to read; what a caller asked for is the caller's, and leaves the engine redacted when the session says so.
		bool redact = origin == WriteOrigin.Caller;
		return RunAsync<CommandResult>(
			_driver.Platform.Timing.CommandSettle,
			token => SendCommandCoreAsync(command, effective, origin, redact, token),
			cancellationToken);
	}

	/// <summary>Asks the write gate about a command of a caller, and refuses it when the gate does not allow it. The text of the engine is never asked about.</summary>
	/// <param name="command">The command as the caller passed it.</param>
	/// <param name="options">The options of the command, which decide whether the session normalizes it.</param>
	/// <param name="origin">Whose text it is.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the gate.</param>
	/// <returns>A task that completes when the command may be written.</returns>
	/// <exception cref="DeviceUnsupportedException">The gate denied the command; nothing of it was written. When the
	/// session already sent commands of its caller (<see cref="HasSentCommands"/>) or something that changes the device
	/// (<see cref="HasSentChanges"/>), <see cref="NetTillerException.DeviceStateImpact"/> is
	/// <see cref="DeviceStateImpact.Unknown"/>, because they may have changed the device; otherwise it is
	/// <see cref="DeviceStateImpact.None"/>.</exception>
	private ValueTask AdmitCommandAsync(string command, CommandOptions options, WriteOrigin origin, CancellationToken cancellationToken) =>
		origin == WriteOrigin.Caller ? AdmitAsync(WriteKind.Command, PlannedTextOf(command, options), HasSentCommands || HasSentChanges, cancellationToken) : ValueTask.CompletedTask;

	/// <summary>Notes that the session is about to hand a command of its caller to the device.</summary>
	/// <param name="origin">Whose text the command is; only a command of the caller is noted.</param>
	/// <param name="intent">What the call declares about the command (<see cref="CommandOptions.Intent"/>); a configuration retrieval declares that it reads. Only the retry class of a later failure depends on it.</param>
	/// <remarks>The note is made before the write and not after the reply, so a command whose write or reply failed still counts: it may have reached the device.</remarks>
	private void NoteCommandSent(WriteOrigin origin, CommandIntent intent)
	{
		if (origin == WriteOrigin.Caller)
		{
			Volatile.Write(ref _commandsSent, 1);

			// A command of the caller can be any command, as the lease failure policy treats it too: it counts as a change, so no failure from here on is retriable. Not when the call declares that it only reads; any other value counts as a change.
			if (intent != CommandIntent.ReadOnly)
			{
				_context.NoteChange();
			}
		}
		else if (EngineCommandsChangeDevice)
		{
			_context.WatchChanges();
		}
	}

	/// <summary>Gets or sets whether the commands that the engine sends now change the device (a staging directory, a move over a file, a delete), unlike the commands of its own that only read.</summary>
	/// <value><see langword="false"/> unless the code that sends such a command sets it for the time of that command.</value>
	internal bool EngineCommandsChangeDevice { get; set; }

	/// <summary>Gets the text that a send of a command writes, without its line terminator: the text the write gate is asked about and the text a dry run reports.</summary>
	/// <param name="command">The command as the caller passed it.</param>
	/// <param name="options">The options of the command, which decide whether the session normalizes it.</param>
	/// <returns>The command without the white space at its end while <see cref="CommandOptions.AppendEnter"/> is on, otherwise the command as it was passed.</returns>
	private static string PlannedTextOf(string command, CommandOptions options) => options.AppendEnter ? command.TrimEnd() : command;

	/// <summary>Creates the result of a command that was planned and not sent.</summary>
	/// <param name="command">The command as the caller passed it.</param>
	/// <param name="options">The options of the command.</param>
	/// <returns>A result with <see cref="CommandResult.IsDryRun"/> set, the text a send would have written, an empty output, and no duration: the time of the session when the command was planned is both its start and its end.</returns>
	private CommandResult PlanCommand(string command, CommandOptions options)
	{
		DateTimeOffset plannedAt = _context.TimeProvider.GetUtcNow();
		return new CommandResult
		{
			Command = command,
			Output = string.Empty,
			StartedAt = plannedAt,
			FinishedAt = plannedAt,
			IsDryRun = true,
			PlannedText = PlannedTextOf(command, options),
		};
	}

	// Asks the write gate, and sends the command in the scope that the driver says the device takes it in.
	private async ValueTask<CommandResult> SendCommandCoreAsync(string command, CommandOptions options, WriteOrigin origin, bool redact, CancellationToken cancellationToken)
	{
		await AdmitCommandAsync(command, options, origin, cancellationToken).ConfigureAwait(false);

		if (options.DryRun)
		{
			return PlanCommand(command, options);
		}

		bool scoped = await _driver.EnterCommandScopeAsync(_context, command, cancellationToken).ConfigureAwait(false);
		CommandResult result;
		try
		{
			result = options.ReadUntilQuiet
				? await ExchangeUntilQuietAsync(command, options, origin, redact, cancellationToken).ConfigureAwait(false)
				: await ExchangeUntilPromptAsync(command, options, origin, redact, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (scoped && ReferenceEquals(Volatile.Read(ref _shellSafeFailure), ex))
		{
			await LeaveCommandScopeAfterFailureAsync(ex).ConfigureAwait(false);
			throw;
		}

		if (scoped)
		{
			await _driver.LeaveCommandScopeAsync(_context, cancellationToken).ConfigureAwait(false);
		}

		return result;
	}

	// The shell is at its prompt, so the scope is left before the failure reaches the caller; a shell that cannot be brought back is given up.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure of the command is the one that must reach the caller.")]
	private async ValueTask LeaveCommandScopeAfterFailureAsync(Exception failure)
	{
		try
		{
			// Not the token of the caller: the failure can be its cancellation. The read timeout bounds the wait.
			await _driver.LeaveCommandScopeAsync(_context, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			NetTillerLog.IgnoredFailure(_logger, ex, DeviceType);
			// The failure no longer says that the shell is at its prompt.
			Volatile.Write(ref _shellSafeFailure, null);
			GiveUp(failure);
		}
	}

	// The read that ends at a prompt, or at the pattern the caller names.
	private async ValueTask<CommandResult> ExchangeUntilPromptAsync(string command, CommandOptions options, WriteOrigin origin, bool redact, CancellationToken cancellationToken)
	{
		TimeProvider time = _context.TimeProvider;
		long start = time.GetTimestamp();
		DateTimeOffset startedAt = time.GetUtcNow();
		string commandString = options.AppendEnter ? AsTypedLine(command) : command;
		if (redact)
		{
			_context.NoteSentLines([commandString]);
		}

		string? replyEnd = string.IsNullOrEmpty(options.ReplyEndPattern) ? null : options.ReplyEndPattern;
		bool switchesContext = SwitchesContext(command);

		// Not for a command after which the prompt is another one anyway, nor when the prompt does not end the reply.
		if (options.RefreshPrompt && replyEnd is null && !switchesContext)
		{
			await RefreshPromptAsync(cancellationToken).ConfigureAwait(false);
		}

		// Set after the refresh: what is read for the prompt is no output of the command.
		int limit = options.MaxBufferedOutputLength ?? _options.MaxBufferedOutputLength;
		_context.Limit = limit;
		TimeSpan readTimeout = _context.ResolveTimeout(options.ReadTimeout ?? _options.ReadTimeout);

		NoteCommandSent(origin, options.Intent);
		long sentAt = time.GetTimestamp();
		await _context.WriteRawAsync(commandString, origin, cancellationToken).ConfigureAwait(false);

		string echoed = string.Empty;
		string trimmedCommand = commandString.Trim();
		bool verifyEcho = trimmedCommand.Length > 0 && (_options.VerifyCommandEchoOverride ?? options.VerifyCommandEcho ?? true);
		if (verifyEcho)
		{
			echoed = await ReadCommandEchoAsync(trimmedCommand, TimeSpanMath.Min(EchoWait(readTimeout), Remaining(readTimeout, sentAt)), limit, cancellationToken).ConfigureAwait(false);
		}

		// A budget that the echo used up is over, also when the reply arrived with it.
		TimeSpan remaining = Remaining(readTimeout, sentAt);
		if (remaining == TimeSpan.Zero)
		{
			throw ReplyTimedOut(echoed, readTimeout);
		}

		ReadResult reply = await _context.ReadAsync(
			new ReadSpec
			{
				// Without the Enter there is no line that the device has to end first.
				Patterns = EndOfReply(replyEnd, switchesContext, verifyEcho && options.AppendEnter),
				Timeout = remaining,
				Settle = TimeSpanMath.Min(_driver.Platform.Timing.CommandSettle, remaining),
				MaxLength = Math.Max(1, limit - echoed.Length),
				AssemblePrompt = replyEnd is null,
			},
			cancellationToken).ConfigureAwait(false);

		if (reply.Truncated || echoed.Length >= limit)
		{
			throw _context.LimitExceeded();
		}

		if (reply.TimedOut)
		{
			throw ReplyTimedOut(echoed + reply.Text, readTimeout);
		}

		if (_interruptions.Of(reply) is var interruption and not ReplyInterruption.None)
		{
			string? question = QuotedQuestion(interruption, reply);
			_ = await AnswerInterruptionAsync(interruption, question, _context.ResolveTimeout(_options.ReadTimeout), limit - echoed.Length - reply.Text.Length, cancellationToken).ConfigureAwait(false);
			throw ShellSafe(CommandInterrupted(interruption, question));
		}

		string? prompt = null;
		if (replyEnd is null)
		{
			// The read may have ended at the last line of a prompt of several lines, and the mode can show in a line above it.
			int block = _context.Prompt.MultiLineStart(reply.Text);
			if (block >= 0)
			{
				_context.Prompt.Observe(reply.Text[block..]);
			}

			prompt = _context.CurrentPrompt;
		}

		if (switchesContext)
		{
			_ = await _context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		}

		string raw = echoed + reply.Text;
		string cleaned = CleanReply(raw, new ReplyCleanup(options.StripCommandEcho, commandString, options.StripPrompt));
		string? failureMatch = FindFailureMatch(cleaned, options);
		if (redact)
		{
			cleaned = GivenToCaller(cleaned, raw, replyEnd is null || _context.EndsAtPrompt(raw));
			prompt = prompt is null ? null : _context.Emit(prompt);
		}

		(IReadOnlyList<ParsedRecord>? parsed, string? parseError) = failureMatch is null ? ApplyParser(commandString, cleaned, options, cancellationToken) : (null, null);

		return new CommandResult
		{
			Command = command,
			Output = cleaned,
			Prompt = prompt,
			Duration = time.GetElapsedTime(start),
			StartedAt = startedAt,
			FinishedAt = time.GetUtcNow(),
			Failed = failureMatch is not null,
			FailureMatch = failureMatch,
			Parsed = parsed,
			ParseError = parseError,
		};
	}

	// The read that ends when the output goes quiet.
	private async ValueTask<CommandResult> ExchangeUntilQuietAsync(string command, CommandOptions options, WriteOrigin origin, bool redact, CancellationToken cancellationToken)
	{
		TimeProvider time = _context.TimeProvider;
		long start = time.GetTimestamp();
		DateTimeOffset startedAt = time.GetUtcNow();
		int limit = options.MaxBufferedOutputLength ?? _options.MaxBufferedOutputLength;
		_context.Limit = limit;
		TimeSpan readTimeout = _context.ResolveTimeout(options.ReadTimeout ?? DefaultTimingReadTimeout);
		string commandString = options.AppendEnter ? AsTypedLine(command) : command;
		bool verifyEcho = _options.VerifyCommandEchoOverride ?? options.VerifyCommandEcho ?? false;

		if (redact)
		{
			_context.NoteSentLines([commandString]);
		}

		NoteCommandSent(origin, options.Intent);
		await _context.WriteRawAsync(commandString, origin, cancellationToken).ConfigureAwait(false);

		string echoed = string.Empty;
		string trimmedCommand = commandString.Trim();
		if (trimmedCommand.Length > 0 && verifyEcho)
		{
			echoed = await ReadCommandEchoAsync(trimmedCommand, EchoWait(readTimeout), limit, cancellationToken).ConfigureAwait(false);
		}

		// Quiet-period read: the end of the output is the end of the traffic, not a prompt. Only a caller that asks for it gets this.
		ReadResult read = await _context.ReadAsync(
			new ReadSpec
			{
				Mode = ReadMode.Quiet,
				Settle = options.QuietPeriod > TimeSpan.Zero ? options.QuietPeriod : TimeSpan.FromMilliseconds(100),
				Timeout = readTimeout,
				MaxLength = Math.Max(1, limit - echoed.Length),
			},
			cancellationToken).ConfigureAwait(false);

		if (read.Truncated || echoed.Length >= limit)
		{
			throw _context.LimitExceeded();
		}

		if (read.TimedOut)
		{
			throw _context.TimeoutOf(
				echoed + read.Text,
				readTimeout,
				QuietEndTimeoutMessage(readTimeout, "CommandOptions.ReadTimeout"));
		}

		if (SwitchesContext(command))
		{
			_ = await _context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		}

		string cleaned = CleanReply(echoed + read.Text, new ReplyCleanup(options.StripCommandEcho, commandString, options.StripPrompt));
		string? failureMatch = FindFailureMatch(cleaned, options);
		if (redact)
		{
			cleaned = GivenToCaller(cleaned, echoed + read.Text, _context.EndsAtPrompt(echoed + read.Text));
		}

		(IReadOnlyList<ParsedRecord>? parsed, string? parseError) = failureMatch is null ? ApplyParser(commandString, cleaned, options, cancellationToken) : (null, null);

		return new CommandResult
		{
			Command = command,
			Output = cleaned,
			Duration = time.GetElapsedTime(start),
			StartedAt = startedAt,
			FinishedAt = time.GetUtcNow(),
			Failed = failureMatch is not null,
			FailureMatch = failureMatch,
			Parsed = parsed,
			ParseError = parseError,
		};
	}

	// What the caller is given of a reply: the text as printed, or redacted when the session redacts its output. A reply that did not reach the prompt can stop inside a line or a block, so a part of a line that had not ended is
	// masked whole, and the device still owes the rest: the next reply is masked.
	private string GivenToCaller(string cleaned, string raw, bool atPrompt)
	{
		if (_context.OutputRedaction is null)
		{
			return cleaned;
		}

		if (!atPrompt)
		{
			int lastStart = cleaned.LastIndexOf('\n') + 1;
			string last = cleaned[lastStart..];
			int found = last.Length == 0 ? -1 : raw.LastIndexOf(last, StringComparison.Ordinal);
			bool ended = last.Length == 0 || (found >= 0 && found + last.Length < raw.Length && raw[found + last.Length] is '\r' or '\n');
			if (!ended)
			{
				cleaned = string.Concat(cleaned.AsSpan(0, lastStart), ConfigRedactor.MASK);
			}
		}

		string given = _context.EmitReply(cleaned);
		if (atPrompt)
		{
			_context.CloseReply();
		}
		else
		{
			_context.LeaveReplyOpen();
		}

		return given;
	}

	/// <summary>Finds the text of <see cref="CommandOptions.FailedWhenContains"/> that the output contains.</summary>
	/// <param name="output">The cleaned output of the command.</param>
	/// <param name="options">The options of the command.</param>
	/// <returns>The first text of the list, in list order, that <paramref name="output"/> contains by ordinal comparison, or <see langword="null"/> when there is none or the options list none.</returns>
	private static string? FindFailureMatch(string output, CommandOptions options)
	{
		if (options.FailedWhenContains is not { Count: > 0 } texts)
		{
			return null;
		}

		foreach (string text in texts)
		{
			if (output.Contains(text, StringComparison.Ordinal))
			{
				return text;
			}
		}

		return null;
	}

	// Whether the command moves the session into another context of the device, which changes the prompt the later commands end at.
	private bool SwitchesContext(string command)
	{
		PromptSpec prompt = _driver.Platform.Prompt;
		return prompt.ContextSwitchPattern is { } pattern && _context.Patterns.Get(pattern, prompt.ContextSwitchPatternOptions).IsMatch(command);
	}

	/// <summary>Creates the message of a read that waited for the output to go quiet and ran out of time.</summary>
	/// <param name="timeout">The time that was waited.</param>
	/// <param name="setting">The name of what sets that time for the call.</param>
	/// <returns>One sentence that holds no device text.</returns>
	internal static string QuietEndTimeoutMessage(TimeSpan timeout, string setting) =>
		$"No quiet period followed any output within the {timeout.TotalSeconds:0.###} seconds waited; {setting} sets that wait and zero removes the limit, while DeviceConnectionOptions.ReadTimeoutOverride supersedes it for the whole connection.";

	private (IReadOnlyList<ParsedRecord>? Records, string? Error) ApplyParser(string commandString, string output, CommandOptions options, CancellationToken cancellationToken)
	{
		if (!options.ParseOutput)
		{
			return (null, null);
		}

		string? error;
		string raiseMessage;
		ICliOutputParser? parser = _options.OutputParser;
		if (parser is null)
		{
			error = ParseFailureText.NoParser();
			raiseMessage = error;
		}
		else
		{
			string command = commandString.Trim();
			IReadOnlyList<string> platforms = _driver.GetTemplatePlatforms(DeviceType);
			string? hostname = _context.Prompt.Base.Length > 0 ? _context.Prompt.Base : null;

			ParseOutcome outcome;
			try
			{
				outcome = CliOutputParserInvoker.TryParse(parser, platforms, command, output, hostname, options.TemplateName, cancellationToken);
			}
			catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
			{
				// The whole reply was read before the parser was asked, so a parse that is cancelled leaves the shell at its prompt, and the session stays usable.
				throw ShellSafe(ex);
			}

			if (CliOutputParserInvoker.IsStructured(outcome))
			{
				return (outcome.Records, null);
			}

			// A template that fits the output and finds no row is a success without records.
			if (outcome.Status == ParseStatus.Empty)
			{
				return ([], null);
			}

			raiseMessage = ParseFailureText.ForStatus(outcome.Status);
			error = outcome.Error ?? raiseMessage;
		}

		if (options.ThrowOnParseError)
		{
			// The detail stays in CommandResult.ParseError. The whole output was read before this point, so the shell is at a prompt.
			throw ShellSafe(new DeviceReadException(raiseMessage));
		}

		return (null, error);
	}
}
