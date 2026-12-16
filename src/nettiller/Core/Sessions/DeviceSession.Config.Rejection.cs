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
}
