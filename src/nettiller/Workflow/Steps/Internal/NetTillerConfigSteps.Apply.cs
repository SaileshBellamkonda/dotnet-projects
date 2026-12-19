// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

internal sealed partial class NetTillerConfigSteps
{
	private async Task<DeviceConfigResultV2> ApplyAsync(
		IDeviceOperations operations,
		DeviceConfigRequestV2 request,
		ConfigOptions applyOptions,
		string? commitModelDeviceType,
		bool candidateDiscardedOnExit,
		bool sharedCandidate,
		FailureContext context,
		CancellationToken cancellationToken)
	{
		long startTimestamp = _executor.TimeProvider.GetTimestamp();
		DeviceConfigOptions flags = request.Options;

		// Check-then-apply: a retry of a push that already succeeded is detected here and not repeated.
		if (request.Guard is { } guard)
		{
			CommandResult check;
			try
			{
				// The guard only reads, by what a guard is: its failure stays one that can be repeated, and the session does not count it as a change, so a failure before the first line stays one before a change too.
				check = await operations.SendCommandAsync(guard.Command, new CommandOptions { Intent = CommandIntent.ReadOnly }, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
			{
				// The step deadline elapsed while the guard's check ran: no line was written and no commit was sent, so this is a plain timeout even when the
				// push commits (the executor would call it an unknown commit outcome, and the workflow would read the device back for nothing).
				operations.NoteOperationFailure(ex);
				throw CreateDeadlineFailure(context, applyOptions, request, ex, linesSent: 0);
			}

			string checkOutput = check.Output ?? string.Empty;

			if (!string.IsNullOrEmpty(guard.SkipIfMatches) && NetTillerPatterns.IsMatch(guard.SkipIfMatches, checkOutput, "guard skip"))
			{
				return new DeviceConfigResultV2(
					Applied: false,
					Skipped: true,
					Duration: _executor.TimeProvider.GetElapsedTime(startTimestamp));
			}

			if (!string.IsNullOrEmpty(guard.RequireMatches) && !NetTillerPatterns.IsMatch(guard.RequireMatches, checkOutput, "guard requirement"))
			{
				throw _executor.CreateLoggedFailure(context.Operation, context.DeviceType, context.Target, DeviceErrorCodes.VERIFY_FAILED, "The guard precondition was not met, so the configuration was not applied.");
			}
		}

		ConfigResult? applied = null;
		NetTillerException? failure = null;
		try
		{
			// A caller that saves after this send asks to be refused now where its save could only be refused later: where a commit is what persists and there is no save command. The session knows its platform, so it is asked: a dry run of this send with the save
			// is judged as the send is and writes nothing. Only a send that commits asks; one that does not is the persistence rule's to refuse.
			if (request.RequireSaveSupport && applyOptions.CommitAfter)
			{
				_ = await operations.SendConfigAsync(request.Commands, applyOptions with { SaveAfter = true, ExitConfigMode = true, DryRun = true }, cancellationToken).ConfigureAwait(false);
			}

			applied = await operations.SendConfigAsync(request.Commands, applyOptions, cancellationToken).ConfigureAwait(false);
		}
		catch (NetTillerException ex) when (IsMidPushFailure(ex, operations.ConfigLinesSent))
		{
			failure = ex;

			// From here the failure is this step's: a rejection is returned as a result, and any other failure is raised anew, which the Core client cannot
			// tie to what the session declared. Reporting it now, before the rollback runs on the session, lets the session apply its by-instance rule: a rejection
			// that Core declared harmless leaves the shell state known, and anything else makes the session close without a graceful logout.
			operations.NoteOperationFailure(ex);
		}
		catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
		{
			// The step deadline elapsed while the lines were being sent. A cancellation is not a NetTillerException, so the executor would raise a plain timeout
			// that cannot tell whether the device was touched; the count is read here, where it is known, and the failure says whether lines had been accepted.
			// Read before the session is told: the report may close the connection. No rollback runs past the deadline (its own send would be cancelled at once).
			int sentBeforeDeadline = operations.ConfigLinesSent;
			operations.NoteOperationFailure(ex);
			throw CreateDeadlineFailure(context, applyOptions, request, ex, sentBeforeDeadline);
		}

		// Read before anything else runs on the session: the rollback's own send resets the count.
		int linesSent = operations.ConfigLinesSent;

		DeviceConfigException? rejection = failure as DeviceConfigException;
		bool errorDetected = rejection is not null || applied is { ErrorDetected: true };
		bool failed = failure is not null || errorDetected;

		// The count includes a rejected line, which the device did not accept; any other failure may have hit a line that the device applied. What a rejected line
		// left on the device is what Core reports (the line index and the lines the device still holds), not a guess from the command text.
		RejectionOutcome outcome = errorDetected
			? ClassifyRejection(rejection, request.Commands, applyOptions, linesSent, candidateDiscardedOnExit)
			: new RejectionOutcome(LineRejected: false, Math.Max(0, linesSent), ReportedRetainedLineCount: null, DeviceHoldsNone: false, StateUnknown: false);
		bool lineRejected = outcome.LineRejected;
		int linesAccepted = outcome.LinesAccepted;

		// The last line written is the rejected one, or the one a failure may have hit, so it is not known to have been taken. A refused later step (the commit) comes after the device took every line.
		int linesTaken = errorDetected && !lineRejected ? linesSent : linesSent - 1;

		// A request pattern that is too expensive for the output would be evaluated again by the rollback, and time out the same way.
		bool requestPatternTimedOut = failure is not null && NetTillerPatterns.TimedOutOnRequestPattern(failure, request.ErrorPattern);

		RollbackReport rollback = RollbackReport.NotRun;
		if (failed && !requestPatternTimedOut && request.RollbackCommands is { Count: > 0 } rollbackCommands)
		{
			// A commit line in the middle of a push on a shared candidate made the lines before it live and left the ones after it out. The rollback lines are written for the whole change, so sent whole they would
			// also remove what was never applied, so none is sent. A commit line as the last line leaves nothing out, and after a confirmed commit the whole change is live.
			if (sharedCandidate && applied is not { Committed: true } && CommitLineAmong(request.Commands, Math.Min(linesTaken, request.Commands.Count - 1)))
			{
				rollback = new RollbackReport(Attempted: false, RolledBack: false, Error: null, CommittedPartway: true);
			}

			// Inverse lines are only safe once the device holds something to undo: a failure before the first line (entering configuration mode timed out), a rejection
			// of the first line, and a rejection after which the device holds none of the earlier lines (the candidate was discarded, the FortiOS block was aborted) all
			// leave it untouched, and "no ..." lines would remove configuration that was there before.
			else if (linesAccepted < 1)
			{
				rollback = new RollbackReport(Attempted: false, RolledBack: false, Error: null, NothingSent: !outcome.DeviceHoldsNone, DeviceHoldsNone: outcome.DeviceHoldsNone, CommitRefused: !outcome.LineRejected, PositionUnknown: outcome.PositionUnknown, Discarded: outcome.Discarded);
			}
			else if (outcome.StateUnknown)
			{
				// The driver could not tell what the device holds, and in some of those cases (a discard or an abort that did not finish) its shell may be mid-command or inside a
				// block: a rollback sent then could land anywhere or remove configuration that was there before, so none is sent, and the failure says that
				// the device may hold part of the change.
				rollback = new RollbackReport(Attempted: false, RolledBack: false, Error: null, StateUnknown: true);
			}
			else if (failure is DeviceConnectionException)
			{
				// The connection closed between two writes: every line the rollback would send fails at once (the transport refuses a write once the channel is gone),
				// so the rollback is not attempted, and the failure says the device may hold part of the change.
				rollback = new RollbackReport(Attempted: false, RolledBack: false, Error: null, ConnectionLost: true);
			}
			else if (applyOptions.DiscardCandidateOnError)
			{
				// The request chose the discard over inverse lines, and after a discard that is not confirmed they would act on a candidate whose state is not known.
				rollback = new RollbackReport(Attempted: false, RolledBack: false, Error: null, DiscardRequested: true);
			}
			else if (sharedCandidate && applyOptions.CommitAfter && applied is not { Committed: true } && !CommitLineAmong(request.Commands, linesTaken))
			{
				// No commit of the change is known to have succeeded (a commit line counts only when the device took it), so the lines are not known to be live: they may be pending in the shared candidate.
				// Core discards it only for a rejected line, a write-gate refusal or a refused commit, and only when the send armed a discard. Inverse lines committed now could delete what the change never added,
				// and the commit would activate everything else that is pending, so none is sent.
				rollback = new RollbackReport(Attempted: false, RolledBack: false, Error: null, PendingInSharedCandidate: true);
			}
			else
			{
				// A failure after the commit made the whole change live: its inverse is safe, and on a shared candidate it takes effect only with a commit of its own.
				bool commitRollback = sharedCandidate && applyOptions.CommitAfter;
				rollback = await RollBackAsync(operations, request, rollbackCommands, commitRollback, commitModelDeviceType, cancellationToken).ConfigureAwait(false);
			}
		}

		// The device may hold part of the change when it still holds accepted lines (linesAccepted is what it holds after a rejection) and no rollback is confirmed; a raised failure says so in its reason.
		// A push that did not fail has nothing to undo, whatever it wrote: a success is never partial, and without a rollback or a partial change the outcome is NotNeeded.
		bool partiallyApplied = failed && (linesAccepted >= 1 || rollback.CommittedPartway) && !rollback.RolledBack;
		NetTillerRollbackOutcome rollbackOutcome = rollback.Outcome(partiallyApplied);
		string? errorLine = rejection?.Command ?? applied?.ErrorLine;

		if (requestPatternTimedOut)
		{
			string unsafeNote = string.Concat(
				request.RollbackCommands is { Count: > 0 } ? " The rollback commands were not run, because they use the same error pattern." : string.Empty,
				partiallyApplied ? " Configuration lines had been accepted, so the device may hold part of the change. Read its configuration to verify it." : string.Empty);
			throw _executor.CreateLoggedFailure(context.Operation, context.DeviceType, context.Target, DeviceErrorCodes.UNSUPPORTED, NetTillerFailureMapper.REGEX_TIMEOUT_MESSAGE + unsafeNote, failure, rollbackOutcome, rollback.Attempted, partiallyApplied);
		}

		if (failure is not null && rejection is null)
		{
			// The push failed for a reason other than a rejected line (a read timeout, a lost prompt, a mode failure, a flood of output).
			NetTillerFailureInfo info = _executor.Describe(failure);
			throw _executor.CreateLoggedFailure(context.Operation, context.DeviceType, context.Target, info.Code, info.Message + DescribeRollback(rollback, request.RollbackCommands, partiallyApplied), failure, rollbackOutcome, rollback.Attempted, partiallyApplied);
		}

		// A rollback that the deadline cut off leaves the session mid-command, so the rejection is raised even when the request would have had it
		// returned: a failure that leaves the operation is what makes the client close the connection at once instead of logging out gracefully.
		if (errorDetected && ((flags & DeviceConfigOptions.OnErrorRaiseException) == DeviceConfigOptions.OnErrorRaiseException || rollback.Interrupted))
		{
			string message = string.IsNullOrEmpty(errorLine)
				? "The device rejected the configuration."
				: $"The device rejected the configuration line '{errorLine}'.";
			throw _executor.CreateLoggedFailure(context.Operation, context.DeviceType, context.Target, DeviceErrorCodes.CONFIG_REJECTED, message + DescribeRollback(rollback, request.RollbackCommands, partiallyApplied), rejection, rollbackOutcome, rollback.Attempted, partiallyApplied);
		}

		bool skipOutput = (flags & DeviceConfigOptions.SkipOutput) == DeviceConfigOptions.SkipOutput;
		bool returnOnError = (flags & DeviceConfigOptions.OnErrorReturnOutput) == DeviceConfigOptions.OnErrorReturnOutput;
		(string? output, bool truncated) = !skipOutput || (errorDetected && returnOnError)
			? NetTillerOutputPolicy.Cap(_executor.Scrub(rejection?.Output ?? applied?.Output), _executor.Options.MaxOutputLength)
			: (null, false);

		// A count of one is how a rejected first line reads to the workflow (nothing accepted). A commit or a save that the device refused, after the only
		// line of the change was accepted, is not that: the count is then reported as unknown (zero), which the workflow reads as "earlier lines may be there".
		int reportedLines = errorDetected && !lineRejected && linesSent == 1 ? 0 : linesSent;

		return new DeviceConfigResultV2(
			Applied: !errorDetected,
			Skipped: false,
			ErrorDetected: errorDetected,
			ErrorLine: errorLine is null ? null : NetTillerOutputPolicy.Bound(_executor.Scrub(errorLine), MAX_ERROR_LINE_LENGTH),
			Output: output,
			OutputTruncated: truncated,
			Saved: applied?.Saved ?? false,
			Committed: applied?.Committed ?? false,
			RolledBack: rollback.RolledBack,
			RollbackError: rollback.Error,
			Duration: _executor.TimeProvider.GetElapsedTime(startTimestamp))
		{
			RollbackAttempted = rollback.Attempted,
			Rollback = rollbackOutcome,

			// A rejected configuration is the same answer to the same lines: the push is not retriable as it stands, and the category is the library's for a rejected line.
			FailureKind = errorDetected ? DeviceFailureKind.ConfigRejected : null,
			IsRetriable = errorDetected ? false : null,
			LinesSent = reportedLines,

			// Null unless the worker established it: after a rejected line (Core's count, or the zero of a private candidate that was discarded) and after a refused commit on a private candidate.
			RetainedLineCount = errorDetected ? outcome.ReportedRetainedLineCount : null,
		};
	}

	/// <summary>
	/// Creates the failure of a push that the step deadline cut off before the send ended (in the guard's check or while the lines were being sent).
	/// </summary>
	/// <param name="context">Where the failure is logged.</param>
	/// <param name="applyOptions">The options of the send; only <see cref="ConfigOptions.CommitAfter"/> matters here.</param>
	/// <param name="request">The request; its rollback commands are named in the message when they could not run.</param>
	/// <param name="cause">The cancellation that the deadline caused.</param>
	/// <param name="linesSent">How many lines the session had written when the deadline elapsed, read before the session was told.</param>
	/// <returns>
	/// A <see cref="DeviceErrorCodes.TIMEOUT"/> failure, or <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/> when a commit may have been sent, flagged as partially
	/// applied when at least one line had been accepted.
	/// </returns>
	/// <remarks>
	/// The commit is written only after every line of the change was, so a deadline that elapses with fewer lines written than the request has cannot have committed
	/// anything: the failure is then a plain timeout (flagged when lines were accepted, because they may be live, or staged in the candidate configuration of a
	/// commit-model platform), and the workflow ends the push as failed instead of reading the device back for a commit that was never sent. With every line
	/// written the deadline may have cut the last reply, the commit, or a later step, so a push that commits is an unknown commit outcome, as the executor reports
	/// it for any other timeout.
	/// </remarks>
	private StepFailureException CreateDeadlineFailure(FailureContext context, ConfigOptions applyOptions, DeviceConfigRequestV2 request, OperationCanceledException cause, int linesSent)
	{
		bool partial = linesSent >= 1;
		bool commitMayHaveBeenSent = applyOptions.CommitAfter && linesSent >= request.Commands.Count;

		string note = string.Concat(
			partial && !commitMayHaveBeenSent
				? applyOptions.CommitAfter
					? " Configuration lines had been accepted, but no commit had been sent, so the change is not in effect; the device may still hold the lines in its candidate configuration. Read its configuration to verify it."
					: " Configuration lines had been accepted, so the device may hold part of the change. Read its configuration to verify it."
				: string.Empty,
			partial && request.RollbackCommands is { Count: > 0 } ? " The rollback commands were not run, because the step timeout had elapsed." : string.Empty);
		return _executor.CreateLoggedTimeoutFailure(context.Operation, context.DeviceType, context.Target, commitMayHaveBeenSent, cause, partial, note);
	}

	private async Task<RollbackReport> RollBackAsync(
		IDeviceOperations operations,
		DeviceConfigRequestV2 request,
		IReadOnlyList<string> rollbackCommands,
		bool commit,
		string? commitModelDeviceType,
		CancellationToken cancellationToken)
	{
		try
		{
			// The request's rollback lines are sent whole: the retained line count only decided that the rollback runs, and the list is never trimmed to the lines the
			// device holds, so the caller's list has to be safe to run when only a prefix of the change is on the device.
			// Without a commit the lines of a commit-model platform only reach the candidate, which is not a rollback in effect. Only a shared candidate gets one: a private candidate is
			// discarded with the session, and committing inverse lines against a configuration that never had the change could remove configuration that was there before.
			ConfigResult result = await operations.SendConfigAsync(rollbackCommands, BuildRollbackOptions(request, commit), cancellationToken).ConfigureAwait(false);
			if (result.ErrorDetected)
			{
				return new RollbackReport(true, false, _executor.SafeMessage(string.IsNullOrEmpty(result.ErrorLine)
					? "The device rejected the rollback."
					: $"The device rejected the rollback line '{result.ErrorLine}'."));
			}

			return commitModelDeviceType is null || result.Committed
				? new RollbackReport(true, true, null)
				: new RollbackReport(true, false, _executor.SafeMessage($"The rollback lines were applied to the candidate configuration only and were not committed, because device type '{commitModelDeviceType}' applies configuration only when it is committed. Read the device configuration to confirm its state."));
		}
		catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
		{
			operations.NoteOperationFailure(ex);

			// The step deadline cut the rollback off. It must not replace the failure that triggered it (the executor would report a timeout,
			// or an unknown commit outcome, in place of the rejection or the lost prompt); the rollback is reported as not finished instead, and
			// ApplyAsync raises the failure (Interrupted) so that the client, which sees a failure, closes the interrupted session at once.
			return new RollbackReport(true, false, "The rollback did not finish before the step timeout, so the device may still hold part of the change. Read the device configuration to verify it.", Interrupted: true);
		}
		catch (DeviceCommitOutcomeUnknownException ex) when (ex.CommitConfirmed)
		{
			// The device confirmed the rollback commit; only a later step failed, so the rollback is in effect.
			operations.NoteOperationFailure(ex);
			return new RollbackReport(true, true, null);
		}
		catch (NetTillerException ex)
		{
			// The failure is reported next to the original one instead of being raised, so the session has to be told: a rollback that timed out may have
			// left a command running (a rejected rollback line is a failure Core declared harmless, which the session recognizes by instance).
			operations.NoteOperationFailure(ex);

			// A failed rollback must not mask the failure that triggered it; it is reported alongside it. The rollback sends the request's error pattern too.
			return new RollbackReport(true, false, NetTillerPatterns.TimedOutOnRequestPattern(ex, request.ErrorPattern)
				? _executor.SafeMessage(NetTillerFailureMapper.REGEX_TIMEOUT_MESSAGE)
				: _executor.Describe(ex).Message);
		}
	}

	private static string DescribeRollback(RollbackReport rollback, IReadOnlyList<string>? rollbackCommands, bool partiallyApplied)
	{
		if (rollbackCommands is not { Count: > 0 })
		{
			return partiallyApplied
				? " Configuration lines had been accepted and no rollback commands were requested, so the device may hold part of the change."
				: string.Empty;
		}

		if (rollback.CommittedPartway)
		{
			return " The push has a commit line before the failure, so the lines before that commit stay live. The rollback commands were not run, because they are written for the whole change. Later lines may still be pending in the shared candidate configuration, where any later commit activates them. Read the running and the candidate configuration.";
		}

		if (rollback.NothingSent)
		{
			return " No configuration line had been accepted by the device, so the rollback commands were not run.";
		}

		if (rollback.DeviceHoldsNone && rollback.Discarded)
		{
			return " The candidate configuration was discarded, so the device holds none of the configuration lines of the send and the rollback commands were not run.";
		}

		if (rollback.DeviceHoldsNone && rollback.PositionUnknown)
		{
			return " Whether the device refused a configuration line or a later step could not be told. The accepted configuration lines were held only in a candidate configuration that is discarded when the session ends, so the rollback commands were not run.";
		}

		if (rollback.DeviceHoldsNone && rollback.CommitRefused)
		{
			return " The device refused the commit, and the configuration lines that had been accepted were held only in a candidate configuration that is discarded when the session ends, so the rollback commands were not run.";
		}

		if (rollback.DeviceHoldsNone)
		{
			return " The device holds none of the configuration lines that came before the rejected one (the candidate configuration was discarded, or the open block was aborted), so the rollback commands were not run.";
		}

		if (rollback.StateUnknown)
		{
			return " What the device holds after the rejection could not be established, so the rollback commands were not run and the device may hold part of the change. Read its configuration to verify it.";
		}

		if (rollback.DiscardRequested)
		{
			return " The request discards the candidate configuration on error (DiscardCandidateOnError), so the rollback commands were not run and the device may hold part of the change. Read its configuration to verify it.";
		}

		if (rollback.PendingInSharedCandidate)
		{
			return " No commit of the change is known to have succeeded, so the rollback commands were not run: the configuration lines the device accepted may still be pending in the shared candidate configuration (Core did not discard it: it held changes before the send, or the discard was not run or not confirmed), and any later commit, by anyone, activates them. Read the candidate configuration and discard it.";
		}

		if (rollback.ConnectionLost)
		{
			return " The connection to the device was lost after configuration lines had been accepted, so the rollback commands could not be run and the device may hold part of the change.";
		}

		return rollback.RolledBack
			? " The rollback commands were applied."
			: $" The rollback commands did not succeed: {rollback.Error}";
	}
}
