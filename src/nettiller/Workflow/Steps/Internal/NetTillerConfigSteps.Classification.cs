// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

internal sealed partial class NetTillerConfigSteps
{
	private static ConfigSource ToCoreSource(DeviceConfigSource source) => source switch
	{
		DeviceConfigSource.Startup => ConfigSource.Startup,
		_ => ConfigSource.Running,
	};

	// Tells whether a failure of the send is the failure of a push that was under way, which the step reports (the rollback, the partial flag) instead of
	// letting the executor classify it. The test is what the session had written, not the exception type alone: the device may hold part of the change once a
	// configuration line was written (DeviceSession.ConfigLinesSent >= 1), whatever went wrong afterwards. A read timeout, a lost prompt, a rejected line, a
	// connection that closed between two lines, a failure to leave configuration mode, an unsupported save: all of these leave lines behind.
	//
	// Three types count at any line count: a rejected line, a failed read, and a lost prompt. A failure to enter configuration mode can look like a read
	// failure (a device that is slow to echo "configure terminal" raises a read timeout before the first line is written), and the type cannot tell the two
	// apart, so ApplyAsync reads the count again before it rolls back and reports "no line accepted" when it is zero.
	//
	// Three kinds of failure do not count:
	//  - a failure to connect or to authenticate (a host key, a login, a connect timeout): raised while a session is opened, before anything is sent, so it
	//    never counts, whatever the count says.
	//  - a commit whose outcome is unknown: that is not a DeviceReadException on purpose, the change may be active, and inverse commands sent into a session
	//    whose commit is still running would race it, so it propagates without a rollback, and the workflow reads the device back. The same holds for a
	//    failure after a confirmed commit (leaving configuration mode, saving): the change is on the device, and Core raises it as the same exception type.
	//    A bare DeviceConnectionException after every line of a push that commits is the write of the commit line itself failing, which the device never saw: Core
	//    wraps every failure after the commit line was written (the commit dialog, the IOS-XR commit step) as a DeviceCommitOutcomeUnknownException,
	//    so this step relies on that classification and reports it as a push under way (the lines may be staged in the candidate), not as an unknown commit.
	//  - any other failure while the count is zero: a refused option or a failure to enter configuration mode (DeviceUnsupportedException, DeviceModeException,
	//    DeviceConnectionException before the first write) left the device untouched, so it propagates for the executor to classify.
	private static bool IsMidPushFailure(NetTillerException exception, int linesSent)
		=> exception is DeviceConfigException or DeviceReadException or DevicePromptNotFoundException
			|| (linesSent >= 1 && exception is not (DeviceCommitOutcomeUnknownException or DeviceAuthenticationException or DeviceHostKeyException or DeviceConnectTimeoutException));

	// The fallback of ClassifyRejection, for a rejection that carries neither DeviceConfigException.LineIndex nor RetainedLineCount (a result that reports the error
	// pattern, an exception that a fake or an older Core raised, and the refusal of a commit or a save, which Core raises without a line index). Tells whether the
	// rejection that ended a send was of a configuration line, which is not accepted, or of a step that follows the lines (the commit, the save), which comes after
	// every line was accepted. Only those three can be rejected. A send stops at the first rejected line, so a rejected line is the last one written, and Core names it
	// in the exception. A commit or a save is rejected only after every line was written, and names its own command, so the two can only be confused when a commit or a
	// save was requested and every line was written, and then the command decides. Null means that it cannot be told which of the two was refused.
	private static bool? RejectedALine(DeviceConfigException? exception, IReadOnlyList<string> commands, ConfigOptions options, int linesSent)
	{
		if (exception is null)
		{
			// A result that says the error pattern matched: the send stopped at the rejected line.
			return true;
		}

		bool laterStepPossible = (options.CommitAfter || options.SaveAfter) && linesSent == commands.Count;
		if (!laterStepPossible)
		{
			return true;
		}

		return linesSent < 1 ? false : NamesLastLine(exception.Command, commands, linesSent);
	}

	// Whether the command that Core names in the exception is the last line that was sent. A session that redacts its output names it with spans of it masked, so a name that holds the mask is compared with every sent line
	// redacted the same way, by the built-in rules: it places the rejection only when it is exactly the redaction of the last line and of no other. A name that is nothing but the mask, that is the redaction of no line (an
	// added rule masked it, or it is another command) or of more than one, or of an earlier line only, places nothing (null).
	private static bool? NamesLastLine(string? named, IReadOnlyList<string> commands, int linesSent)
	{
		if (named is null || !named.Contains(ConfigRedactor.MASK, StringComparison.Ordinal))
		{
			return string.Equals(named, commands[linesSent - 1].Trim(), StringComparison.Ordinal);
		}

		if (string.IsNullOrWhiteSpace(named.Replace(ConfigRedactor.MASK, string.Empty, StringComparison.Ordinal)))
		{
			return null;
		}

		int matches = 0;
		bool matchesLast = false;
		for (int index = 0; index < linesSent; index++)
		{
			if (string.Equals(ConfigRedactor.Redact(commands[index].Trim()), named, StringComparison.Ordinal))
			{
				matches++;
				matchesLast = index == linesSent - 1;
			}
		}

		return matches == 1 && matchesLast ? true : null;
	}

	// Tells what a rejection leaves on the device. Core reports the position of the rejected line (LineIndex) and how many of the leading lines the device still holds
	// after the driver cleaned up (RetainedLineCount: a confirmed discard of the candidate leaves 0, a FortiOS block that was aborted leaves the lines before the
	// block), so the count is read from the exception. The count GATES whether the rollback runs; it never trims the rollback: the request's commands are sent whole, so
	// they have to be safe to run when only a prefix of the change is on the device. An out-of-range value (a negative LineIndex or one past the last line, a negative
	// RetainedLineCount or one above LineIndex) is not a state a device can be in, so it is read as absent, never clamped into a claim about the device. The order matters:
	//  1. A private candidate (DiscardsUncommittedOnExit: IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux): the lines were accepted into a candidate that leaving configuration mode
	//     discards, which Core does not model in RetainedLineCount (it equals LineIndex there). The count is not trusted; this method knows what the discard means, so it reports
	//     zero (see NothingLeftBehind): after a rejected line, and after a refused commit, none of the lines is on the device, no inverse line is sent into the dead candidate, and
	//     nothing is partial. The exception is a push that commits in the middle (a commit line among the lines written, the rejected line included, since a rejected commit
	//     may have taken effect): the lines before that commit are live, so the reading is the conservative one it always was (the lines before the rejected one count as
	//     accepted and no count is reported). A refused save cannot reach this method on such a platform: after a confirmed commit Core reports it as a commit that completed
	//     (CommitOutcomeUnknown, never rolled back), and a save without a commit is refused before anything is sent.
	//  2. Both are known: the device holds RetainedLineCount of them, and that is what is reported. A zero after at least one accepted line means that the device
	//     holds none of them (LineIndex >= 1, so a rejected first line, which never held anything, is not read as a discard).
	//  3. LineIndex is known and RetainedLineCount is not (or is out of range: negative, or above LineIndex): the driver could not establish it (a discard that failed midway, an
	//     abort that did not leave the block, a FortiOS send that began inside a block an earlier send left open, a line of the send that is itself abort, exit or quit). The device
	//     may hold up to LineIndex lines, and in some of those cases the shell is in an unknown state too: no rollback is run (a rollback sent then could land anywhere or undo
	//     configuration that was there before), and the failure says that the device may hold part of the change.
	//  4. No position and a count of zero: a refused commit whose lines Core discarded and confirmed, so the device holds none of them.
	//  5. Neither is known: the fallback, RejectedALine. When it cannot tell which step was refused, every sent line counts as one the device may hold and, as in 3, no rollback is run (except on a private candidate
	//     that was not committed, which holds nothing whichever step it was).
	private static RejectionOutcome ClassifyRejection(DeviceConfigException? exception, IReadOnlyList<string> commands, ConfigOptions options, int linesSent, bool candidateDiscardedOnExit)
	{
		// A position outside the lines of the send (negative, or past the last line) is read as absent: it must never pass for the rejection of the first line.
		if (exception?.LineIndex is not { } lineIndex || lineIndex < 0 || lineIndex >= commands.Count)
		{
			bool? position = RejectedALine(exception, commands, options, linesSent);
			bool lineRejected = position == true;
			int accepted = Math.Max(0, lineRejected ? linesSent - 1 : linesSent);

			// A refused commit exists only when the send commits. The lines written so far are the ones a commit line could have made live (the rejected line included).
			if (candidateDiscardedOnExit && (lineRejected || options.CommitAfter) && !CommitLineAmong(commands, linesSent))
			{
				return NothingLeftBehind(lineRejected, accepted, positionUnknown: position is null);
			}

			// Which step was refused is not known: that the last line was rejected cannot be assumed (nothing might then be undone although the device took it) nor can the opposite (its inverse might remove what was there before).
			if (position is null)
			{
				return new RejectionOutcome(LineRejected: false, accepted, ReportedRetainedLineCount: null, DeviceHoldsNone: false, StateUnknown: true);
			}

			// A count of zero without a position is a refused commit whose lines Core discarded and confirmed.
			if (exception?.RetainedLineCount == 0)
			{
				return NothingLeftBehind(lineRejected, accepted, discarded: true);
			}

			// A count outside 0 to accepted is read as absent too (never clamped): a negative count would otherwise read as "the device holds none" and end the push
			// with neither a rollback nor a partial flag.
			int held = exception?.RetainedLineCount is { } retained && retained >= 0 && retained <= accepted ? retained : accepted;
			return new RejectionOutcome(lineRejected, held, ReportedRetainedLineCount: null, DeviceHoldsNone: false, StateUnknown: false);
		}

		if (candidateDiscardedOnExit)
		{
			// The rejected line is included in the scan: a rejected commit line may have taken effect.
			return CommitLineAmong(commands, lineIndex + 1)
				? new RejectionOutcome(LineRejected: true, lineIndex, ReportedRetainedLineCount: null, DeviceHoldsNone: false, StateUnknown: false)
				: NothingLeftBehind(lineRejected: true, lineIndex);
		}

		// Absent, or not a number of lines the device could hold (negative, or more than the lines before the rejected one): unknown, and reported as unknown.
		if (exception.RetainedLineCount is not { } retainedLines || retainedLines < 0 || retainedLines > lineIndex)
		{
			return new RejectionOutcome(LineRejected: true, lineIndex, ReportedRetainedLineCount: null, DeviceHoldsNone: false, StateUnknown: lineIndex >= 1);
		}

		return new RejectionOutcome(LineRejected: true, retainedLines, retainedLines, DeviceHoldsNone: lineIndex >= 1 && retainedLines == 0, StateUnknown: false);
	}

	// What a rejection leaves on a platform whose private candidate is discarded when the session leaves configuration mode, when no commit line ran: the lines that were
	// accepted went into a candidate that no longer exists, so the device holds none of them. The retained count is reported as zero, which is what a workflow reads
	// as "none of the earlier lines is there", and the rollback is not run: the inverse lines would only be sent into a new, empty candidate (without a commit), which undoes
	// nothing and would be reported as a rollback attempt. DeviceHoldsNone is set only when lines were accepted at all (a rejected first line is NothingSent, as on every platform).
	private static RejectionOutcome NothingLeftBehind(bool lineRejected, int accepted, bool positionUnknown = false, bool discarded = false)
		=> new(lineRejected, LinesAccepted: 0, ReportedRetainedLineCount: 0, DeviceHoldsNone: accepted >= 1, StateUnknown: false, PositionUnknown: positionUnknown, Discarded: discarded);

	// Whether one of the first count lines is a commit command (DeviceDriver.IsCommitLine). A commit in the middle of a push makes the lines before it live, whatever the
	// platform does with an uncommitted candidate.
	private static bool CommitLineAmong(IReadOnlyList<string> commands, int count)
	{
		for (int index = 0; index < count && index < commands.Count; index++)
		{
			if (commands[index] is { } line && DeviceDriver.IsCommitLine(line))
			{
				return true;
			}
		}

		return false;
	}

	private static ConfigOptions BuildApplyOptions(DeviceConfigRequestV2 request)
	{
		DeviceConfigOptions flags = request.Options;
		ConfigOptions options = new()
		{
			ExitConfigMode = (flags & DeviceConfigOptions.StayInConfigMode) != DeviceConfigOptions.StayInConfigMode,
			ReadTimeout = request.ReadTimeout,
			SaveAfter = (flags & DeviceConfigOptions.SaveAfter) == DeviceConfigOptions.SaveAfter,
			CommitAfter = (flags & DeviceConfigOptions.CommitAfter) == DeviceConfigOptions.CommitAfter,
			DiscardCandidateOnError = (flags & DeviceConfigOptions.DiscardCandidateOnError) == DeviceConfigOptions.DiscardCandidateOnError,
			CommitComment = request.CommitComment,
			CommitTimeout = request.CommitTimeout,
			ErrorPattern = ResolveErrorPatternOption(request),

			// Always on: where Core can discard the candidate it does, whatever the request's rollback commands are, because inverse lines of a failure before the commit are never sent into a shared candidate.
			AutomaticRollback = true,
		};

		return options;
	}

	private static ConfigOptions BuildRollbackOptions(DeviceConfigRequestV2 request, bool commit)
	{
		// Never DiscardCandidateOnError: what it discards is the change that is being undone, together with the inverse lines.
		return new ConfigOptions
		{
			ReadTimeout = request.ReadTimeout,
			ErrorPattern = ResolveErrorPatternOption(request),
			AutomaticRollback = false,
			CommitAfter = commit,
			CommitTimeout = commit ? request.CommitTimeout : null,
		};
	}

	// The request's own pattern always wins. Without one, DeviceConfigOptions.NoDefaultErrorPattern explicitly opts out (an empty ConfigOptions.ErrorPattern); otherwise
	// this returns null, so Core resolves its own per-platform default (DeviceDriver.DefaultErrorPattern) - the same for the push and its in-session rollback, since
	// both call this method.
	private static string? ResolveErrorPatternOption(DeviceConfigRequestV2 request)
	{
		if (!string.IsNullOrEmpty(request.ErrorPattern))
		{
			return request.ErrorPattern;
		}

		return (request.Options & DeviceConfigOptions.NoDefaultErrorPattern) == DeviceConfigOptions.NoDefaultErrorPattern ? string.Empty : null;
	}

	private void ThrowIfConfigWouldNotPersist(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions options)
	{
		// An unregistered device type is left to the client, which reports it when it resolves the connection.
		if (_executor.ResolveDeviceType(target) is { } deviceType && _registry.TryResolve(deviceType, out DeviceDriver? driver))
		{
			try
			{
				driver.ThrowIfConfigWouldNotPersist(deviceType, commands, options);
			}
			catch (DeviceUnsupportedException exception) when (commands.Count != 0 && options.ErrorPattern is null && driver.DefaultErrorPattern.Length == 0)
			{
				// Core's message names ConfigOptions.ErrorPattern, a member the caller of a request never sees: this adds the two members of the request that do the same.
				throw new DeviceUnsupportedException($"{exception.Message} On a request, set ErrorPattern, or set DeviceConfigOptions.NoDefaultErrorPattern in Options (NoDefaultErrorPattern on a ConfigChangeV2) to accept that a rejected line is reported as accepted.", exception);
			}
		}
	}

	private void ThrowIfCommitOnlyIsPointless(DeviceTarget target)
	{
		if (_executor.ResolveDeviceType(target) is { } deviceType
			&& _registry.TryResolve(deviceType, out DeviceDriver? driver)
			&& driver.DiscardsUncommittedOnExit)
		{
			throw _executor.CreateFailure(
				DeviceErrorCodes.UNSUPPORTED,
				$"Config/Commit is not supported for device type '{deviceType}': its uncommitted configuration belongs to the session and is discarded when the session ends, so a commit in a new session commits nothing. Use Config/Send with the CommitAfter option to send and commit the change together.");
		}
	}

	// Whether the candidate configuration of the device type is private to the session and discarded when the session leaves configuration mode (IOS-XR, VyOS, Huawei
	// VRPv8, Nokia SR Linux): the lines accepted before a rejected one are then in a candidate that no longer exists, which Core does not model in DeviceConfigException.RetainedLineCount.
	private bool CandidateDiscardedOnExit(DeviceTarget target)
		=> _executor.ResolveDeviceType(target) is { } deviceType && _registry.TryResolve(deviceType, out DeviceDriver? driver) && driver.DiscardsUncommittedOnExit;

	// Whether the candidate configuration of the device type is shared and stays after the session (Junos, PAN-OS).
	private bool SharesCandidate(DeviceTarget target)
		=> _executor.ResolveDeviceType(target) is { } deviceType && _registry.TryResolve(deviceType, out DeviceDriver? driver) && driver.SupportsCandidateDiscard;

	private string? CommitModelDeviceType(DeviceTarget target)
		=> _executor.ResolveDeviceType(target) is { } deviceType && _registry.TryResolve(deviceType, out DeviceDriver? driver) && driver.RequiresCommitToPersist
			? deviceType
			: null;
}
