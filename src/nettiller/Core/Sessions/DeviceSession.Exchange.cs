// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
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
