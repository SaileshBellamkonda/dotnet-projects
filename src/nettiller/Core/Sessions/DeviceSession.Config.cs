// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;

using GoldBull.NetTiller.Core.Drivers;
using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
	// How much of the line that is searched for the text of a rejection is looked at; a rejection message is short, and a longer line is not one.
	private const int CONFIG_REJECTION_LINE_WINDOW = 512;

	/// <summary>Sends configuration lines.</summary>
	/// <param name="commands">The configuration lines, in order; each is one line without a line break or control character.</param>
	/// <param name="options">Optional configuration options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the configuration result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="commands"/> is <see langword="null"/>; nothing was sent.</exception>
	/// <exception cref="ArgumentException">
	/// Nothing was sent: a line is <see langword="null"/>, or a line or <see cref="ConfigOptions.ConfigModeCommand"/> holds a line break or a control character; or the output of the session is redacted
	/// (<see cref="NetTillerOptions.RedactCommandOutput"/>) and a line holds <see cref="ConfigRedactor.MASK"/>. <b>Lines are on the device</b>, not committed: with <see cref="ConfigOptions.CommitAfter"/>, a driver of the host's own refused, after
	/// the last line, the commit it was about to write (see <see cref="CommitPlan"/> and <see cref="DeviceDriver.CommitPlanAsync"/>).
	/// </exception>
	/// <exception cref="DeviceUnsupportedException">
	/// Nothing was sent: the checks of the request found that the options ask for something the platform cannot do, such as <see cref="ConfigOptions.SaveAfter"/> on a platform that needs a commit to persist
	/// and has no save command (IOS XR, Junos, PAN-OS), with or without <see cref="ConfigOptions.CommitAfter"/>, or on
	/// lines without <see cref="ConfigOptions.CommitAfter"/> on one that needs a commit and has a save command (VyOS,
	/// Huawei VRPv8, Nokia SR Linux), or without it on a session of such a platform that holds lines of an earlier send
	/// that are not committed; the write gate of the session (see <see cref="DeviceConnectionOptions.WriteGate"/>) refused
	/// the list; or the session redacts its
	/// output and cannot remember more of the sent lines that hold a secret. Configuration mode was entered and no line was written: <see cref="ConfigOptions.DiscardCandidateOnError"/> found uncommitted changes already in the candidate.
	/// <b>Lines are on the device</b>: the write gate refused a line as it was about to be written (the lines before it stay written, see <see cref="ConfigLinesSent"/>); or a driver of the host's own refused its commit or
	/// its save.
	/// </exception>
	/// <exception cref="DeviceConfigException">
	/// The device rejected a line (the error pattern matched, or the line left the device waiting for input that a platform describes: see <see cref="PromptSpec.ArgumentQuestionPattern"/> and <see cref="PromptSpec.PagerPattern"/>); what the device
	/// still holds of the lines before it is <see cref="DeviceConfigException.RetainedLineCount"/>. Or, after every line was written, the device refused or declined the commit of <see cref="ConfigOptions.CommitAfter"/>, or refused the save of a
	/// send without a commit.
	/// </exception>
	/// <exception cref="DeviceModeException">The device did not enter configuration mode (no line was written), or did not leave it after the lines.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">With <see cref="ConfigOptions.CommitAfter"/>: the commit line
	/// was written and its outcome is not known, or the commit completed and a later step of the call failed
	/// (<see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/>; the change is on the device).</exception>
	/// <exception cref="DeviceReadTimeoutException">A reply did not arrive within its timeout: of entering the mode (no line was written), of the echo or the reply of a line, or of a later step. The lines written up to then are on the device.</exception>
	/// <exception cref="DeviceReadException">
	/// Before the first write: <see cref="ConfigOptions.ErrorPattern"/> or <see cref="ConfigOptions.EchoBypassPattern"/> is
	/// not a valid regular expression, or the bypass pattern took too long on a line. Later: the channel closed or another
	/// read failed; the lines written up to then are on the device. Also later: the error
	/// pattern took too long to evaluate on the reply of a line, or a pattern that judges the save of a send without a
	/// commit did on the reply of the save. The inner exception is then the <see cref="RegexMatchTimeoutException"/>,
	/// <see cref="NetTillerException.IsRetriable"/> is <see langword="false"/>, and it is not known whether the device
	/// accepted the
	/// line or saved the configuration; nothing is discarded or committed. The same holds for every other pattern that runs
	/// out of match time from the first line, or from the save command, on (of the prompt, of a question, of a pager, of
	/// the confirmation of a save): the failure is not retriable. One that runs out before that, while the mode is entered
	/// for example, is retriable.
	/// </exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than <see cref="NetTillerOptions.MaxBufferedOutputLength"/> allows; the lines written up to then are on the device.</exception>
	/// <exception cref="DevicePromptNotFoundException">The prompt was not found again after a line that changes what it shows (see <see cref="PromptSpec.ContextSwitchPattern"/>), or by a later step; the lines written up to then are on the device.</exception>
	/// <exception cref="DeviceConnectionException">A write found the connection gone; the lines written before it are on the device.</exception>
	/// <exception cref="ObjectDisposedException">The session is closing or closed; nothing of this call was sent.</exception>
	/// <exception cref="InvalidOperationException">Another operation runs on the session; nothing of this call was sent.</exception>
	/// <remarks>
	/// <para>
	/// Every line is inspected before the first is written, so a bad line 500 cannot leave the device with the 499 before it. The request is also checked by <see cref="Preflight"/> before anything is
	/// sent. When the device rejects a line, the lines after it are not sent, and the session leaves configuration mode before the exception is thrown. A failure or a cancellation after the first line was written can leave the change partly or
	/// fully applied: <see cref="ConfigLinesSent"/> says how many lines were written, and the exception type alone does not say that the device is unchanged.
	/// </para>
	/// <para>
	/// When the device refuses or declines the commit of <see cref="ConfigOptions.CommitAfter"/>, the session leaves configuration mode before the exception is thrown, whatever
	/// <see cref="ConfigOptions.ExitConfigMode"/> says: lines in a candidate that goes with the mode are dropped. Lines in a shared candidate (Junos, PAN-OS) are discarded first
	/// where the send discards on failure (<see cref="ConfigOptions.AutomaticRollback"/>, <see cref="ConfigOptions.DiscardCandidateOnError"/>), and stay pending otherwise. A session
	/// that cannot leave the mode no longer vouches for the shell.
	/// </para>
	/// <para>
	/// A session with a write gate asks it about the whole list, the configuration-mode command of the caller, the commit and the save included, before the first line is written, so a line that is refused leaves the device
	/// untouched. It then asks about each line again as the line is written, as the last guard; a refusal there is handled like a rejected line (the session leaves configuration mode and, where the options ask for it, discards
	/// the candidate), and the lines before it stay written. If that cleanup fails, the session no longer vouches for the shell. A send that has nothing of the caller to write (no line, no configuration-mode command of the
	/// caller, no commit, no save) is not shown to the gate, because a request holds at least one write. The refusal reports what the device still holds as a rejected line on the same platform does
	/// (<see cref="NetTillerException.DeviceStateImpact"/>), so a step that reads it does not take a partly applied send for one that changed nothing.
	/// </para>
	/// <para>
	/// From the first line, or from the save command of a send without lines, on, no failure of the send is retriable (<see cref="NetTillerException.IsRetriable"/> is <see langword="false"/>, a read that timed out, a lost connection or
	/// a lost prompt included), because the device may have acted on what it received, and <see cref="NetTillerException.DeviceStateImpact"/> is <see cref="DeviceStateImpact.None"/> only where the device itself confirmed that it holds none
	/// of it. A failure before that, while the mode is entered for example, stays as retriable as its type says.
	/// </para>
	/// <para>
	/// With <see cref="ConfigOptions.DryRun"/> the request is checked and the whole list is shown to the write gate as for a send, and the call then returns before anything is written: configuration mode is not entered, no line is
	/// written, nothing is committed or saved, and the candidate is not read. The result is the planned one (<see cref="ConfigResult.IsDryRun"/>, <see cref="ConfigResult.PlannedLines"/>), and <see cref="ConfigLinesSent"/> is <c>0</c>.
	/// </para>
	/// <para>
	/// The request is checked, and <see cref="ConfigLinesSent"/> is reset, when the send starts and not when the call is made: a call that is refused because another operation runs (or the session is closing)
	/// changes nothing, so the count of the send that is running stays what it was. A request that is refused fails the returned task.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public Task<ConfigResult> SendConfigAsync(IEnumerable<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(commands);
		ThrowIfDisposed();

		IReadOnlyList<string> list = commands as IReadOnlyList<string> ?? [.. commands];
		ConfigOptions requested = options ?? new ConfigOptions();

		return RunAsync(
			_driver.Platform.Timing.CommandSettle,
			async token =>
			{
				// Reset first, and inside the operation: a send that fails before it writes must not leave the count of an earlier call behind, and a call that was refused because another operation
				// runs never gets here, so it cannot zero the count of the send that is running.
				ConfigLinesSent = 0;

				// The caller's options are judged as the caller wrote them: the platform adjusts them only afterwards. A session does not enforce the persistence rule, because it can stage a
				// candidate and commit it in a later step; the one-shot client does.
				ValidateBeforeSending(() => Preflight.ThrowIfConfigRequestInvalid(_driver, DeviceType, list, requested));

				// A save without a commit also has to hold what an earlier call staged on this session, not only what this call writes.
				if (requested.SaveAfter && !requested.CommitAfter)
				{
					ValidateBeforeSending(ThrowIfASaveWouldNotHoldTheStagedLines);
				}

				// A line with the mask in it is a redacted copy, which sent back would write the mask to the device. Refused before anything, a dry run included.
				if (_context.OutputRedaction is not null)
				{
					ValidateBeforeSending(() => ThrowIfALineHoldsTheMask(list));
				}

				// The write gate judges the whole list, the configuration-mode command, the commit and the save included, before the first line is written and before the clock of the send starts, so a line that is
				// refused leaves the device untouched. Each line is asked about again as it is written (see SendConfigCoreAsync).
				await AdmitConfigAsync(list, requested, token).ConfigureAwait(false);

				// A dry run ends here: the request is valid and the gate has judged the whole list, and nothing, not even the command that enters configuration mode, goes to the device.
				if (requested.DryRun)
				{
					return PlanConfig(list, requested);
				}

				return await SendConfigCoreAsync(list, EffectiveOptions(requested), token).ConfigureAwait(false);
			},
			cancellationToken);
	}

	/// <summary>The message of the refusal of a configuration line that holds the mask while the output of the session is redacted; nothing of the line is part of it.</summary>
	internal const string MASKED_LINE_MESSAGE =
		"A configuration line holds the mask of the redaction, so it is a redacted copy and not the line the device had; nothing was sent. The check applies while NetTillerOptions.RedactCommandOutput is on.";

	private static void ThrowIfALineHoldsTheMask(IReadOnlyList<string> commands)
	{
		if (commands.Any(static line => line.Contains(ConfigRedactor.MASK, StringComparison.Ordinal)))
		{
			throw new ArgumentException(MASKED_LINE_MESSAGE, nameof(commands));
		}
	}

	/// <summary>Creates the result of a configuration send that was planned and not sent.</summary>
	/// <param name="commands">The configuration lines.</param>
	/// <param name="options">The options of the send.</param>
	/// <returns>A result with <see cref="ConfigResult.IsDryRun"/> set, an empty output, no duration, and as the planned
	/// lines the configuration lines exactly as the write gate is asked about them. The command of the mode, the commit and
	/// the save are not lines of the list and are not part of it.</returns>
	private static ConfigResult PlanConfig(IReadOnlyList<string> commands, ConfigOptions options)
	{
		string[] lines = [.. ConfigWritesOf(commands, options).Where(static write => write.Kind == WriteKind.ConfigLine).Select(static write => write.Text)];
		return new ConfigResult
		{
			Output = string.Empty,
			IsDryRun = true,
			PlannedLines = Array.AsReadOnly(lines),
		};
	}

	/// <summary>Gets the options the send runs with: a platform that drops uncommitted lines when the session leaves the configuration mode is left only after a commit.</summary>
	/// <param name="options">The options as the caller wrote them.</param>
	/// <returns>The options with <see cref="ConfigOptions.ExitConfigMode"/> turned off when leaving would discard lines that were not committed.</returns>
	private ConfigOptions EffectiveOptions(ConfigOptions options) =>
		options.ExitConfigMode && !options.CommitAfter && _driver.DiscardsUncommittedOnExit
			? options with { ExitConfigMode = false }
			: options;

	// Sends a set whose request was checked and admitted: enters the mode, writes the lines one at a time, then commits, leaves the mode and saves.
	private async ValueTask<ConfigResult> SendConfigCoreAsync(IReadOnlyList<string> commands, ConfigOptions options, CancellationToken cancellationToken)
	{
		long started = _context.TimeProvider.GetTimestamp();

		// The rules of the send are built before the first write, so that one that is not valid leaves the device untouched.
		string errorPattern = options.ErrorPattern ?? _driver.DefaultErrorPattern;
		LineRules rules = new(
			errorPattern.Length == 0 ? null : _context.Patterns.Get(errorPattern, RegexOptions.Multiline),
			EchoCheckedLines(commands, options, _options.VerifyCommandEchoOverride ?? options.VerifyCommandEcho),
			_context.ResolveTimeout(options.ReadTimeout ?? _options.ConfigReadTimeout),
			options.PromptSuffix?.TrimEnd());

		_context.NoteSentLines(commands.Select(AsTypedLine));

		StringBuilder output = new();
		if (options.EnterConfigMode)
		{
			string? modeCommand = string.IsNullOrEmpty(options.ConfigModeCommand) ? null : options.ConfigModeCommand;
			output.Append(await _driver.EnterConfigAsync(_context, modeCommand, cancellationToken).ConfigureAwait(false));
			EnsureWithinSendLimit(output.Length);
		}

		if (options.DiscardCandidateOnError)
		{
			await ThrowIfTheCandidateIsDirtyAsync(options, cancellationToken).ConfigureAwait(false);
		}
		else if (await CanRollBackAutomaticallyAsync(commands, options, cancellationToken).ConfigureAwait(false))
		{
			// From here the send discards on failure like one that asked for it.
			options = options with { DiscardCandidateOnError = true };
		}

		await SendConfigLinesAsync(commands, options, rules, output, cancellationToken).ConfigureAwait(false);

		if (options.CommitAfter)
		{
			DeviceConfigException? refused = null;
			try
			{
				CommitRequest commit = new() { Comment = options.CommitComment, Timeout = options.CommitTimeout };
				output.Append(await CommitStepAsync(commit, cancellationToken).ConfigureAwait(false));
			}
			catch (DeviceConfigException ex)
			{
				refused = ex;
			}

			if (refused is not null)
			{
				await LeaveAfterRefusedCommitAsync(refused, options, cancellationToken).ConfigureAwait(false);
				ExceptionDispatchInfo.Throw(refused);
			}
		}

		return await CompleteConfigSendAsync(options, output, started, cancellationToken).ConfigureAwait(false);
	}

	// A refused or declined commit leaves the send in configuration mode with the lines in the candidate. The mode is left whatever the options say, so that no later command runs in it and a candidate that
	// goes with the mode is dropped before a later commit can take it.
	private async ValueTask LeaveAfterRefusedCommitAsync(DeviceConfigException refusal, ConfigOptions options, CancellationToken cancellationToken)
	{
		RejectedSendCleanup cleanup = await CleanUpRejectedSendAsync(options with { ExitConfigMode = true }, commitRefused: true, cancellationToken).ConfigureAwait(false);
		if (cleanup.DiscardConfirmed)
		{
			refusal.RecordRetainedLineCount(0);
		}

		if (!cleanup.ShellAtPrompt)
		{
			// The refusal was registered as one that leaves the shell at its prompt, which the failed cleanup disproves.
			_ = Interlocked.CompareExchange(ref _shellSafeFailure, null, refusal);
			GiveUp(refusal);
		}
	}

	private async ValueTask SendConfigLinesAsync(IReadOnlyList<string> commands, ConfigOptions options, LineRules rules, StringBuilder output, CancellationToken cancellationToken)
	{
		// Where the first line is typed: a driver reads from it what an earlier send had left open.
		string startPrompt = _context.CurrentPrompt.Trim();
		for (int index = 0; index < commands.Count; index++)
		{
			await AdmitConfigLineAsync(commands, index, startPrompt, options, cancellationToken).ConfigureAwait(false);

			ConfigLineReply reply = await SendConfigLineAsync(commands[index], index < rules.CheckedLines, rules, cancellationToken).ConfigureAwait(false);
			if (reply.Refused is not null)
			{
				await ThrowRejectedLineAsync(commands, index, startPrompt, options, reply, cancellationToken).ConfigureAwait(false);
			}

			output.Append(reply.Text);
			EnsureWithinSendLimit(output.Length);
		}
	}

	private async ValueTask<ConfigLineReply> SendConfigLineAsync(string command, bool verifyEcho, LineRules rules, CancellationToken cancellationToken)
	{
		string written = AsTypedLine(command);

		// Noted before the write: a write that fails may have reached the device.
		_context.NoteChange();
		_linesStaged |= _driver.RequiresCommitToPersist;

		// The line counts while its write is under way, and no longer when the write fails.
		ConfigLinesSent++;
		try
		{
			await _context.WriteRawAsync(written, WriteOrigin.Caller, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			ConfigLinesSent--;
			throw;
		}


		return await ReadConfigLineReplyAsync(command, written.Trim(), verifyEcho, rules, cancellationToken).ConfigureAwait(false);
	}

	// Only a send that commits and leaves the mode means its lines to take effect now, and only a candidate that reads as clean holds nothing but what the send stages. A commit
	// line would make the lines before it live, where a discard cannot reach them.
	private async ValueTask<bool> CanRollBackAutomaticallyAsync(IReadOnlyList<string> commands, ConfigOptions options, CancellationToken cancellationToken)
	{
		if (!options.AutomaticRollback || !_driver.RollsBackFailedSends
			|| !options.CommitAfter || !options.EnterConfigMode || !options.ExitConfigMode
			|| commands.Count == 0 || commands.Any(DeviceDriver.IsCommitLine))
		{
			return false;
		}

		return await _driver.IsCandidateCleanAsync(_context, cancellationToken).ConfigureAwait(false);
	}

	// Nothing may be discarded that this send did not stage, so changes that are already pending refuse it.
	private async ValueTask ThrowIfTheCandidateIsDirtyAsync(ConfigOptions options, CancellationToken cancellationToken)
	{
		if (await _driver.IsCandidateCleanAsync(_context, cancellationToken).ConfigureAwait(false))
		{
			return;
		}

		NetTillerLog.CandidateNotClean(_logger, DeviceType);
		DeviceUnsupportedException refusal = new(
			$"The candidate configuration of device type '{DeviceType}' already holds uncommitted changes, so the send was refused before any configuration line was written and nothing was discarded (ConfigOptions.DiscardCandidateOnError only discards what the send itself staged). Commit or discard the pending changes first, or send without DiscardCandidateOnError.");

		if (options.ExitConfigMode && !StaysInPrivilegedLogin)
		{
			if (await TryLeaveConfigModeAfterFailureAsync(cancellationToken).ConfigureAwait(false))
			{
				NoteConfigModeLeft();
			}
			else
			{
				GiveUp(refusal);
			}
		}

		throw refusal;
	}

	// The device refused a line: nothing more is written, what the options ask for is cleaned up, and the failure says what the device still holds.
	private async ValueTask ThrowRejectedLineAsync(IReadOnlyList<string> commands, int index, string startPrompt, ConfigOptions options, ConfigLineReply reply, CancellationToken cancellationToken)
	{
		NetTillerLog.ConfigErrorDetected(_logger, DeviceType, index + 1);
		RejectedSendCleanup cleanup = await CleanUpRejectedSendAsync(options, commitRefused: false, cancellationToken).ConfigureAwait(false);
		RejectedSend rejected = new(commands, index, cleanup.DiscardConfirmed, cleanup.DiscardFailed, cleanup.Cleanup) { StartPrompt = startPrompt };

		DeviceConfigException failure = new(RejectedLineMessage(options, rejected))
		{
			LineIndex = index,
			RetainedLineCount = _driver.RetainedLineCountAfterRejection(rejected),
			Command = _context.Scrub(commands[index].TrimEnd()),
			MatchedError = _context.ScrubMatched(reply.Refused!, reply.Text, reply.Position),
			Output = _context.ScrubReply(reply.Text),
		};

		if (cleanup.ShellAtPrompt)
		{
			throw ShellSafe(failure);
		}

		GiveUp(failure);
		throw failure;
	}

	private static string RejectedLineMessage(ConfigOptions options, RejectedSend rejected)
	{
		string message = $"The device rejected configuration command number {rejected.Index + 1} (error pattern matched).";
		if (!options.DiscardCandidateOnError)
		{
			return message;
		}

		return message + rejected switch
		{
			{ DiscardFailed: true } => " The attempt to discard the candidate configuration failed, so it is not known whether the device still holds the lines that came before it.",
			{ DiscardConfirmed: true, CommitLineSent: true } => " The candidate configuration was discarded, but a line of this send may have committed the lines that came before it, so it is not known whether the device still holds them.",
			{ DiscardConfirmed: true } => " The candidate configuration was discarded, so the device holds none of the lines of this send.",
			_ => " The candidate configuration could not be confirmed as discarded, so the device may still hold the lines that came before it.",
		};
	}

	// What follows the lines and their commit. After a commit the change is live, so a failure from here on says so and is not one to retry.
	private async ValueTask<ConfigResult> CompleteConfigSendAsync(ConfigOptions options, StringBuilder output, long started, CancellationToken cancellationToken)
	{
		string step = "collecting the output";
		try
		{
			// The output of the commit counts towards the limit; the replies to leaving the mode and to saving do not, so that a change that is complete is not reported as failed for them.
			EnsureWithinSendLimit(output.Length);

			if (options.ExitConfigMode && !StaysInPrivilegedLogin)
			{
				step = "leaving configuration mode";
				output.Append(await _driver.ExitConfigAsync(_context, cancellationToken).ConfigureAwait(false));
				NoteConfigModeLeft();
			}

			if (options.SaveAfter)
			{
				step = "saving the configuration";
				output.Append(await SaveStepAsync(command: null, confirm: null, confirmResponse: null, cancellationToken).ConfigureAwait(false));
			}

			step = "preparing the output";
			string cleaned = CleanReply(output.ToString(), new ReplyCleanup(RemoveEcho: false, SentCommand: null, options.StripPrompt));
			return new ConfigResult
			{
				Output = _context.TakeReply(cleaned),
				Saved = options.SaveAfter,
				Committed = options.CommitAfter,
				Duration = _context.TimeProvider.GetElapsedTime(started),
			};
		}
		catch (Exception ex) when (options.CommitAfter && ex is not OperationCanceledException)
		{
			// An expression of the platform that runs out of match time on device output fails here as it does in a read.
			Exception failure = ex is RegexMatchTimeoutException timeout ? _context.Engine.PatternTimeout(timeout) : ex;
			DeviceCommitOutcomeUnknownException later = CommitOutcomes.CommitCompletedButLaterStepFailed(failure, step);

			// A refused save and a mode the device would not leave were answered in full, so the shell is where it was.
			throw ex is DeviceConfigException or DeviceModeException ? ShellSafe(later) : later;
		}
	}

	private void EnsureWithinSendLimit(int length) => EnsureWithinBufferedOutputLimit(length, _options.MaxBufferedOutputLength, LinesWrittenNote());

	private string? LinesWrittenNote() =>
		ConfigLinesSent == 0
			? null
			: $"{ConfigLinesSent} configuration line(s) had already been written to the device, so the change may be partly or fully applied: read the device configuration before retrying it or rolling it back.";

	/// <summary>Gets whether the session logged in to the mode that is the configuration mode of its platform, so entering and leaving it is not the session's to do.</summary>
	/// <value><see langword="true"/> for a root shell on a platform whose configuration mode is the privileged shell.</value>
	private bool StaysInPrivilegedLogin => _driver.Platform.Config is { IsEnableMode: true } && DescriptorFlows.IsPrivileged(_context.StartMode);

	/// <summary>What the cleanup after a refused line left behind.</summary>
	/// <param name="ShellAtPrompt">Whether the shell is at a prompt: the cleanup went through, or had nothing to do.</param>
	/// <param name="DiscardConfirmed">Whether the device confirmed that the candidate was discarded.</param>
	/// <param name="DiscardFailed">Whether the discard was cut off, so that it is not known whether it took effect.</param>
	/// <param name="Cleanup">What became of the attempt to leave configuration mode.</param>
	private readonly record struct RejectedSendCleanup(bool ShellAtPrompt, bool DiscardConfirmed, bool DiscardFailed, RejectionCleanup Cleanup);

	/// <summary>Leaves a configuration send that was stopped after some of its lines were written: discards the candidate when the options ask for it, and leaves configuration mode, both best effort.</summary>
	/// <param name="options">The options of the send.</param>
	/// <param name="commitRefused">Whether the send stopped at its commit, after the last line.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the device.</param>
	/// <returns>A task that returns what the cleanup left behind. The cancellation of the caller is the only thing it throws.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Discarding the candidate after a refused line is best effort; the refusal is the failure that must reach the caller.")]
	private async ValueTask<RejectedSendCleanup> CleanUpRejectedSendAsync(ConfigOptions options, bool commitRefused, CancellationToken cancellationToken)
	{
		// On a shared candidate (Junos, PAN-OS) the lines accepted before the rejected one stay pending after the session leaves; with the option the engine discards them first, while the
		// session is still in configuration mode. Only a candidate that read as clean before the first line is discarded. The device has answered everything
		// that was sent, so the shell is at a prompt unless the discard or leaving configuration mode fails: then the state is unknown.
		bool shellAtPrompt = true;
		bool discardConfirmed = false;
		bool discardFailed = false;
		if (options.DiscardCandidateOnError)
		{
			try
			{
				// A commit that took effect without its marker of success leaves nothing pending: a discard would then confirm nothing about the lines.
				if (!commitRefused || !await _driver.IsCandidateCleanAsync(_context, cancellationToken).ConfigureAwait(false))
				{
					discardConfirmed = await _driver.DiscardAsync(_context, cancellationToken).ConfigureAwait(false);
					NetTillerLog.CandidateDiscarded(_logger, DeviceType, discardConfirmed);
					_linesStaged &= !discardConfirmed;
				}
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex)
			{
				// The discard was cut off (a timeout, a closed channel): whether it took effect is not known, and neither is where the shell is.
				discardFailed = true;
				shellAtPrompt = false;
				NetTillerLog.CandidateDiscardFailed(_logger, ex, DeviceType);
			}
		}

		// Leave configuration mode (best effort) so the session is not left mid-configuration. Not after a discard that failed: the shell may be in the middle of it.
		RejectionCleanup cleanup = RejectionCleanup.NotAttempted;
		if (options.ExitConfigMode && !StaysInPrivilegedLogin && !discardFailed)
		{
			shellAtPrompt = await TryLeaveConfigModeAfterFailureAsync(cancellationToken).ConfigureAwait(false);
			cleanup = shellAtPrompt ? RejectionCleanup.Left : RejectionCleanup.Failed;
			if (shellAtPrompt)
			{
				NoteConfigModeLeft();
			}
		}

		return new RejectedSendCleanup(shellAtPrompt, discardConfirmed, discardFailed, cleanup);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Leaving configuration mode after a failure is best effort; the failure that is being reported must reach the caller.")]
	private async ValueTask<bool> TryLeaveConfigModeAfterFailureAsync(CancellationToken cancellationToken)
	{
		try
		{
			_ = await _driver.LeaveConfigAfterFailureAsync(_context, cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex)
		{
			NetTillerLog.IgnoredFailure(_logger, ex, DeviceType);
			return false;
		}
	}

	// Whether this session wrote lines that wait for a commit, on a platform that applies lines only then: a save would not hold them. A commit and a confirmed discard clear it, and so does leaving the configuration mode where that drops them.
	private bool _linesStaged;

	private void ThrowIfASaveWouldNotHoldTheStagedLines()
	{
		if (_linesStaged && _driver.Platform.Save is not null)
		{
			throw new DeviceUnsupportedException(
				$"Device type '{DeviceType}' applies configuration only when it is committed, and this session wrote configuration lines that are not committed, so a save would not hold them. Commit them first, or drop them (where leaving configuration mode discards uncommitted lines, ExitConfigModeAsync does).");
		}
	}

	private void NoteConfigModeLeft() => _linesStaged &= !_driver.DiscardsUncommittedOnExit;

	/// <summary>Reads a configuration from the device.</summary>
	/// <param name="source">The configuration to read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the configuration text.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform cannot display that configuration; nothing was sent.</exception>
	/// <exception cref="DeviceConfigException">The device rejected the command, or returned no text.</exception>
	/// <remarks>The text is the one the device printed, redacted on a session whose output is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>). This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	public Task<string> GetConfigAsync(ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default) =>
		GetConfigAsync(source, null, cancellationToken);

	/// <summary>Reads a configuration from the device with retrieval options.</summary>
	/// <param name="source">The configuration to read.</param>
	/// <param name="options">The retrieval options, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the configuration text.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform cannot display that configuration; nothing was sent. Or
	/// <paramref name="options"/> names a command (<see cref="ConfigRetrievalOptions.Command"/>) and the write gate of the
	/// session refused it (see <see cref="DeviceConnectionOptions.WriteGate"/>); the command of the platform is the
	/// engine's own text and is never asked about.</exception>
	/// <exception cref="DeviceConfigException">The device rejected the command, or returned no text.</exception>
	/// <remarks>The text is the one the device printed, redacted on a session whose output is redacted
	/// (<see cref="NetTillerOptions.RedactCommandOutput"/>); the device is judged to have refused the command on the text as
	/// printed. A retrieval says that it only reads, so a pattern that runs out of match time on its reply leaves the
	/// failure retriable, whichever command it names. This method is asynchronous and supports cancellation via the
	/// <paramref name="cancellationToken"/> parameter.</remarks>
	public async Task<string> GetConfigAsync(ConfigSource source, ConfigRetrievalOptions? options, CancellationToken cancellationToken = default) =>
		_context.TakeReply(await ReadConfigAsync(source, options, cancellationToken).ConfigureAwait(false));

	/// <summary>Reads a configuration as the device printed it, whatever the session redacts: for the engine, which hashes it and redacts the snapshot itself.</summary>
	/// <param name="source">The configuration to read.</param>
	/// <param name="options">The retrieval options, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the configuration text.</returns>
	/// <remarks>The exceptions are those of <see cref="GetConfigAsync(ConfigSource, ConfigRetrievalOptions, CancellationToken)"/>. This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal async Task<string> ReadConfigAsync(ConfigSource source, ConfigRetrievalOptions? options, CancellationToken cancellationToken)
	{
		ThrowIfDisposed();

		string command = options?.Command
			?? _driver.GetConfigCommand(source)
			?? throw ShellSafe(new DeviceUnsupportedException($"Device type '{DeviceType}' cannot display the {source} configuration."));

		ValidateBeforeSending(() => CommandText.ThrowIfNotSingleLine(command, nameof(options)));
		CommandOptions commandOptions = new() { ReadTimeout = options?.ReadTimeout ?? _driver.ConfigRetrievalTimeout, Intent = CommandIntent.ReadOnly };

		// The origin is decided here, where the text enters the session: a command the caller names is the caller's text, the command of the platform is the engine's.
		WriteOrigin origin = options?.Command is null ? WriteOrigin.Engine : WriteOrigin.Caller;
		return await RunAsync(
			_driver.Platform.Timing.CommandSettle,
			async token =>
			{
				CommandResult result = await SendCommandCoreAsync(command, commandOptions, origin, redact: false, token).ConfigureAwait(false);
				string configuration = WithoutOmittedLines(result.Output);
				ThrowIfConfigRetrievalRejected(configuration);
				return configuration;
			},
			cancellationToken).ConfigureAwait(false);
	}

	// Takes out the lines that the platform says are no part of a configuration (ConfigRetrievalSpec.OmittedLinePattern), each with its line feed.
	private string WithoutOmittedLines(string output)
	{
		if (_driver.Platform.Retrieval.OmittedLinePattern is not { } pattern)
		{
			return output;
		}

		Regex omitted = _context.Patterns.Get(pattern, RegexOptions.None);
		StringBuilder? kept = null;
		int copied = 0;
		for (int start = 0; start < output.Length;)
		{
			int lineFeed = output.IndexOf('\n', start);
			int next = lineFeed < 0 ? output.Length : lineFeed + 1;
			ReadOnlySpan<char> line = output.AsSpan(start, (lineFeed < 0 ? output.Length : lineFeed) - start).TrimEnd('\r');
			if (omitted.IsMatch(line))
			{
				kept ??= new StringBuilder(output.Length);
				kept.Append(output, copied, start - copied);
				copied = next;
			}

			start = next;
		}

		return kept is null ? output : kept.Append(output, copied, output.Length - copied).ToString();
	}

	private void ThrowIfConfigRetrievalRejected(string output)
	{
		string? firstLine = FirstLineOfText(output);
		if (firstLine is null)
		{
			throw ShellSafe(new DeviceConfigException(
				$"The device returned no text for the configuration retrieval command, so no configuration was captured. Check that the login may display the configuration (a platform with an enable mode needs the enable secret) and that the command exists on device type '{DeviceType}'."));
		}

		ReadOnlySpan<string> patterns = [ConfigRetrievalErrors.PATTERN, DescriptorErrors.Combine(_driver.Platform, ErrorScope.Retrieval), _driver.DefaultErrorPattern];
		foreach (string pattern in patterns)
		{
			if (pattern.Length > 0 && _context.Patterns.Get(pattern, RegexOptions.IgnoreCase | RegexOptions.Multiline).IsMatch(firstLine))
			{
				throw ShellSafe(new DeviceConfigException(
					$"The device rejected the configuration retrieval command: its reply reads as an error, not as a configuration, so no configuration was captured. Check that the login may display the configuration (a platform with an enable mode needs the enable secret) and that the command is valid on device type '{DeviceType}'. The reply is not part of this message."));
			}
		}
	}

	private static string? FirstLineOfText(string output)
	{
		ReadOnlySpan<char> rest = output;
		while (!rest.IsEmpty)
		{
			int lineFeed = rest.IndexOf('\n');
			ReadOnlySpan<char> line = lineFeed < 0 ? rest : rest[..lineFeed];
			rest = lineFeed < 0 ? default : rest[(lineFeed + 1)..];

			ReadOnlySpan<char> text = line.Trim();
			if (text.IsEmpty || !HoldsMoreThanCaretMarkers(text))
			{
				continue;
			}

			return (text.Length > CONFIG_REJECTION_LINE_WINDOW ? text[..CONFIG_REJECTION_LINE_WINDOW] : text).ToString();
		}

		return null;
	}

	private static bool HoldsMoreThanCaretMarkers(ReadOnlySpan<char> text)
	{
		foreach (char character in text)
		{
			if (character != '^' && !char.IsWhiteSpace(character))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Saves the running configuration.</summary>
	/// <param name="command">The save command, or <see langword="null"/> or blank for the one of the platform.</param>
	/// <param name="confirm"><see langword="false"/> when the device is not going to ask for confirmation; <see langword="null"/> to leave it to the platform.</param>
	/// <param name="confirmResponse">What is typed to the confirmation question, or <see langword="null"/> for the answer of the platform.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the save.</returns>
	/// <exception cref="ArgumentException"><paramref name="command"/> or <paramref name="confirmResponse"/> is not one line of printable text; nothing was sent.</exception>
	/// <exception cref="DeviceUnsupportedException">The platform has no save command, the session holds configuration lines that are not committed, or the write gate refused the save.</exception>
	/// <exception cref="DeviceConfigException">The device refused the save or did not report success; the session is still usable.</exception>
	/// <exception cref="ObjectDisposedException">The session is disposed.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal Task<string> SaveConfigAsync(string? command = null, bool? confirm = null, string? confirmResponse = null, CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.CommandSettle,
			async token =>
			{
				if (command is not null)
				{
					ValidateBeforeSending(() => CommandText.ThrowIfNotSingleLine(command, nameof(command)));
				}

				if (confirmResponse is not null)
				{
					ValidateBeforeSending(() => CommandText.ThrowIfNotSingleLine(confirmResponse, nameof(confirmResponse)));
				}

				ValidateBeforeSending(ThrowIfASaveWouldNotHoldTheStagedLines);
				await AdmitAsync(WriteKind.Save, command?.TrimEnd() ?? string.Empty, token).ConfigureAwait(false);

				return _context.TakeReply(await SaveStepAsync(command, confirm, confirmResponse, token).ConfigureAwait(false));
			},
			cancellationToken);
	}

	// The save of a call and of a send. The write gate was asked before: for a send, together with its lines.
	private async ValueTask<string> SaveStepAsync(string? command, bool? confirm, string? confirmResponse, CancellationToken cancellationToken)
	{
		_context.WatchChanges();
		try
		{
			return confirm is null && confirmResponse is null
				? await _driver.SaveAsync(_context, command, cancellationToken).ConfigureAwait(false)
				: await _driver.SaveWithAnswerAsync(_context, command, confirm, confirmResponse, cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceConfigException ex)
		{
			// The device answered the save in full: the shell is at its prompt.
			_ = ShellSafe(ex);
			throw;
		}
	}

	/// <summary>Commits the candidate configuration.</summary>
	/// <param name="comment">An optional commit comment.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the commit.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no commit model.</exception>
	/// <exception cref="ArgumentException">The comment cannot be placed on the commit line of the platform; nothing was sent.</exception>
	/// <exception cref="DeviceConfigException">The device refused the commit; the session is still usable.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the commit (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	public Task<string> CommitAsync(string? comment = null, CancellationToken cancellationToken = default) =>
		CommitAsync(new CommitRequest { Comment = comment }, cancellationToken);

	/// <summary>Commits the candidate configuration and waits for the outcome for a time of the caller's choosing.</summary>
	/// <param name="comment">An optional commit comment.</param>
	/// <param name="commitTimeout">The time to wait for each reply of the commit, or <see langword="null"/> for the platform's; zero waits without a limit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the commit.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="commitTimeout"/> is negative; thrown before the task is returned, because a wait that is refused after the commit line is written would fail as a read error.</exception>
	/// <exception cref="DeviceUnsupportedException">The platform has no commit model.</exception>
	/// <exception cref="ArgumentException">The comment cannot be placed on the commit line of the platform; nothing was sent.</exception>
	/// <exception cref="DeviceConfigException">The device refused the commit; the session is still usable.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device did not report the outcome within <paramref name="commitTimeout"/>, or a pattern that reads or judges its reply ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the commit (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	public Task<string> CommitAsync(string? comment, TimeSpan? commitTimeout, CancellationToken cancellationToken = default)
	{
		if (commitTimeout is { } timeout)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero, nameof(commitTimeout));
		}

		return CommitAsync(new CommitRequest { Comment = comment, Timeout = commitTimeout }, cancellationToken);
	}

	/// <summary>Commits, checks, or trial-commits the candidate configuration.</summary>
	/// <param name="request">What the commit is to be.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the commit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceUnsupportedException">The platform has no commit model, or cannot honour the request; nothing was sent.</exception>
	/// <exception cref="ArgumentException">The request combines options the commit line cannot carry, or its comment cannot be placed on it; nothing was sent.</exception>
	/// <exception cref="DeviceConfigException">The device refused the commit; the session is still usable.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceReadException">The same failures of a check (<see cref="CommitRequest.Check"/>), which applies nothing. A commit that a driver of the host's own writes without a commit plan raises its failures as they are, and none of them is retriable from its first write on.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the commit (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	[OverloadResolutionPriority(-1)]
	public Task<string> CommitAsync(CommitRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.CommandSettle,
			async token =>
			{
				// The commit is asked about here, where the caller hands it over: the comment is the text, a confirm time is the detail, and a commit with neither is an item with an empty text and no detail, so that a gate can refuse
				// every commit. The commit that a send asks for with CommitAfter is part of the list that the send asks about before its first line, and does not come through here.
				await AdmitCommitAsync(request, token).ConfigureAwait(false);
				return _context.TakeReply(await CommitStepAsync(request, token).ConfigureAwait(false));
			},
			cancellationToken);
	}

	private ValueTask<string> CommitStepAsync(CommitRequest request, CancellationToken cancellationToken) =>
		CommitStepAsync((context, token) => _driver.CommitAsync(context, request, token), applies: !request.Check, cancellationToken);
}
