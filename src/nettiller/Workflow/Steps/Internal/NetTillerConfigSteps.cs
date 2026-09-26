// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Provides the configuration step implementations for workflows, backed by <see cref="INetTillerClient"/>.
/// </summary>
/// <remarks>
/// <para>
/// A thin wrapper over Core: <see cref="SendConfigV2Async"/> adds the check-then-apply guard and the rollback, and
/// <see cref="GetConfigV2Async"/> returns the client's <see cref="ConfigSnapshot"/> scrubbed of the configured secrets and capped. The client reads the configuration, hashes the normalized,
/// unredacted text (<see cref="ConfigSnapshot.Sha256"/>, upper-case hexadecimal, as the contracts publish) and redacts the text (with the built-in redaction rules that its container has in force, see <see cref="ConfigRedactor"/>, extended by
/// <see cref="NetTillerOptions.SecretLinePatterns"/>), so every consumer of NetTiller hashes and redacts identically and this step adds only what belongs to a
/// message in a workflow history: scrubbing the secrets of the credential domain, and the cap.
/// </para>
/// <para>
/// The guard check, the push, and the rollback run as one flow through <see cref="IDeviceRunner"/>, that is, over a single
/// device session. A configuration send that names no <see cref="DeviceConfigRequestV2.ErrorPattern"/> of its own uses the default pattern of the platform's
/// driver (most built-in drivers have one; four platform families whose replies cannot be bound reliably still have none), on both the push and its in-session
/// rollback, unless the request sets <see cref="DeviceConfigOptions.NoDefaultErrorPattern"/> to opt out (no pattern in the
/// request means a rejected line is not detected and the send reads as accepted).
/// </para>
/// <para>
/// Commit safety. Before anything is sent (and before the guard command, outside the rollback flow), a push that could not persist on
/// a commit-model platform is rejected with <see cref="DeviceErrorCodes.CONFIG_REJECTED"/> (<see cref="DeviceDriver.ThrowIfConfigWouldNotPersist"/>;
/// the runner's sessions are deliberately not guarded by Core, so this is the guard of the step path). The same guard refuses a commit request (a push with
/// <see cref="DeviceConfigOptions.CommitAfter"/>, or <see cref="CommitConfigV2Async"/>) for a platform with no commit model as
/// <see cref="DeviceErrorCodes.UNSUPPORTED"/> ("Device type 'x' does not support commit."), before any connection is made: nothing logs in, and no privileged-mode escalation is sent. A standalone
/// <see cref="CommitConfigV2Async"/> on a platform whose candidate configuration is session-scoped is rejected with
/// <see cref="DeviceErrorCodes.UNSUPPORTED"/>, because a new session has nothing to commit. A commit that the device does not confirm is
/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>: it is not rolled back and not retriable, so a workflow verifies the
/// device state first. So is a failure after a commit that did complete (leaving configuration mode, saving; Core reports it as a
/// <see cref="DeviceCommitOutcomeUnknownException"/> with <see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/>): the same code, with a
/// failure reason that says the commit completed but a later step failed. On a platform with a shared candidate configuration (Junos, PAN-OS) the rollback lines of a push that commits are
/// committed too, so that they are in effect; a refused or unconfirmed commit of them is <see cref="NetTillerRollbackOutcome.Unknown"/>. On every other commit-model platform they are sent without a commit, so they only reach the
/// candidate configuration; a rollback there is reported as not rolled back, with the reason, so a result never claims a rollback that is not in effect.
/// </para>
/// <para>
/// <see cref="DeviceConfigOptions.DiscardCandidateOnError"/> is passed to Core as <see cref="ConfigOptions.DiscardCandidateOnError"/> (never to the rollback's own send). A request that sets it without
/// <see cref="DeviceConfigOptions.CommitAfter"/>, with <see cref="DeviceConfigOptions.StayInConfigMode"/>, or without an <c>ErrorPattern</c> is refused with
/// <see cref="DeviceErrorCodes.UNSUPPORTED"/> before a session is opened, and so is one for a device type that cannot discard its candidate (Core decides that). A candidate that already holds
/// uncommitted changes makes Core refuse the send after it connected but before the first line (<see cref="DeviceSession.ConfigLinesSent"/> is zero): <see cref="DeviceErrorCodes.UNSUPPORTED"/>,
/// with no rollback, and the message never quotes what is pending. No rollback line is sent for a request that sets the flag, also when the discard could not be confirmed.
/// </para>
/// <para>
/// Automatic rollback. Core discards the lines of a failed push that commits on Junos and PAN-OS by itself (<see cref="ConfigOptions.AutomaticRollback"/>, which a host can turn off per driver). A request with
/// <c>RollbackCommands</c> turns it off, because those serve every platform, and the commands run instead; a request without them leaves it on.
/// </para>
/// <para>
/// A request that Core would reject only after it connected, or not at all, is refused first, with <see cref="DeviceErrorCodes.UNSUPPORTED"/>, before
/// any session is opened: a negative read or commit timeout, a control character in a configuration line
/// (an embedded line break would run several commands), and a request pattern (<c>ErrorPattern</c>, the guard patterns) that is not a valid
/// regular expression. A pattern that compiles but takes too long to evaluate is the same code, and it is not rolled back: the rollback would
/// evaluate the same pattern again. A call over Telnet is left to the Telnet transport, which refuses the connection unless
/// <c>TelnetOptions.Allow</c> is set (<c>UseTelnetProtocol</c>); that refusal is <see cref="DeviceErrorCodes.UNSUPPORTED"/> as well.
/// </para>
/// <para>
/// The in-session rollback. When a push fails while its lines are being sent and the request has <c>RollbackCommands</c>, the inverse lines are sent in the
/// same session, but only when the device had accepted at least one configuration line. A push is under way, for this purpose, once a line was written
/// (<see cref="DeviceSession.ConfigLinesSent"/> is at least one) whatever went wrong then: a rejected line, a read timeout, a lost prompt, a connection that
/// closed between two lines, a failure to leave configuration mode, or an unsupported save. Only a failure that leaves the count at zero is not: a refused
/// option, a failure to enter configuration mode, or a failure to connect or authenticate (which happens before a session is open, so the send never
/// starts) is raised as the executor classifies it, with no token and no rollback. The count is read right after the failed send, before the rollback's own send
/// resets it, and it counts every line written, the rejected one included: a rejected line is not accepted, so it is taken off again. A failure before the
/// first line (a read timeout while a slow device echoes <c>configure terminal</c>) and a rejection of the first line both leave the device untouched, and inverse
/// lines such as <c>no ip route X</c> sent to it would remove configuration that was already there, so no rollback runs. A failure that is not a
/// rejection (a read timeout, a lost prompt) may have hit a line the device applied, so every line written counts. A rejected line is told from a rejection by the commit or the
/// save (which comes after every line was accepted, so it takes nothing off) by what Core reports: <see cref="DeviceConfigException.LineIndex"/> is the position of the rejected line and
/// <see cref="DeviceConfigException.RetainedLineCount"/> how many of the lines before it the device still holds after the driver cleaned up, and those two decide whether the rollback
/// runs. The count only gates the rollback: the commands of the request are sent whole and are never trimmed to the lines the device holds. When the device holds none of them (the candidate was discarded after a rejected line or a refused commit, by <see cref="DeviceConfigOptions.DiscardCandidateOnError"/> or the automatic rollback of Junos and PAN-OS; the
/// FortiOS block that held them was aborted) no rollback runs and the failure is a plain <c>[NT:ConfigRejected]</c>, without a partial token; a FortiOS count that is positive is
/// what Core reports the device holds, and the rollback commands are then sent whole, so they must be safe to run when only a prefix of the change is on the device. When Core could not establish
/// the count (the count is <see langword="null"/>, or a value that no device could hold, such as a negative one: a discard that failed midway, an abort that did not leave the block, a FortiOS send
/// that began inside a block an earlier send left open, or one with a line that is itself <c>abort</c>, <c>exit</c> or <c>quit</c>) what the device holds is not known, and in some of those
/// cases neither is the state of the shell: no rollback runs, and the failure says that the device may hold part of the change. On the platforms whose private candidate is discarded when configuration mode is
/// left (IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux) Core's count is not trusted (it does not model the discard there; it equals the line index): the lines before the rejected one were accepted
/// only into a candidate that leaving configuration mode discards, so the step reports a retained count of zero, runs no rollback (inverse lines sent into a new, empty candidate undo nothing, and
/// <see cref="DeviceConfigResultV2.RollbackAttempted"/> stays <see langword="false"/>), and the failure carries no partial token. The same holds for a commit that the device refuses after every line was
/// accepted: the lines were staged in the candidate that the refused commit leaves to be discarded, so the count is zero even when the push has a single line. The exception is a push with a commit line of its own
/// (<see cref="DeviceDriver.IsCommitLine"/>) among the lines written, the rejected line included (a rejected commit may have taken effect): the lines before that commit are live, so the reading stays the conservative
/// one (no count is reported, the lines before the rejected one count as accepted, the rollback runs without a commit, and the failure is partial).
/// Only a rejection that carries neither <see cref="DeviceConfigException.LineIndex"/> nor a count (a result that reports the error pattern, or the refusal of a commit or a
/// save) is told from the command it names: a rejected line is the last one written, and the exception carries that line. A connection that closed mid-push leaves nothing to send a rollback over, so the rollback is not attempted;
/// the failure is <see cref="DeviceErrorCodes.CONNECTION_LOST_AFTER_CHANGE"/> when a write found it closed, or <see cref="DeviceErrorCodes.READ_INCOMPLETE"/> when the channel closed while a reply was read (both not retriable), with the partial token and no rollback token. The rollback shares the
/// step deadline: when the deadline cuts it off, the original failure is reported (with the rollback marked as not finished), not a timeout that
/// replaces it, and a rejected line that would have been returned as a result is raised instead, as <see cref="DeviceErrorCodes.CONFIG_REJECTED"/>: the
/// session was interrupted mid-rollback, and a failure that leaves the operation lets the Core client treat its shell state as unknown and close the connection
/// at once, instead of a graceful logout on a device that is probably hung, while the reason keeps both the rejection and the rollback that was cut off.
/// A failure that the step catches and reports in a result, or in a failure it raises anew, is reported to the session
/// (<see cref="IDeviceOperations.NoteOperationFailure"/>) as well, so a session whose shell state Core could not vouch for (a Fortinet block that could not
/// be aborted) never gets a graceful logout either.
/// </para>
/// <para>
/// The rollback outcome has three states (<see cref="NetTillerRollbackOutcome"/>) and every failure of a push says which one it is. <see cref="NetTillerRollbackOutcome.NotNeeded"/> means that the device
/// holds none of the change (no line was accepted, or the discard of the candidate is confirmed) and is written as no token. <see cref="NetTillerRollbackOutcome.RolledBack"/> means that the inverse lines were
/// sent and are in effect (<c>[NT:Rollback=RolledBack]</c>). <see cref="NetTillerRollbackOutcome.Unknown"/> means that the device may hold part of the change: the rollback was sent and did not succeed (<c>[NT:Rollback=Failed]</c>),
/// or it was cut off by the deadline, could not run (a lost connection, a state that Core could not establish), was not requested, or ran only against a candidate that was not committed
/// (<c>[NT:Rollback=Unknown]</c>). A failure raised after the device may have been changed carries the token after its code
/// (<see cref="NetTillerFailure.FormatReason(string, string?, NetTillerRollbackOutcome, bool, bool)"/>), and a <c>[NT:Partial=Yes]</c> token when the device may hold part of
/// the change: at least one accepted line is still held by the device and no rollback is confirmed (none was requested, it failed, or the deadline cut it off; see
/// <see cref="NetTillerFailure.IsPartiallyApplied"/>). The engine delivers only the reason to the workflow, so the tokens are how a raised failure says
/// what a returned result says with <see cref="DeviceConfigResultV2.RollbackAttempted"/>, <see cref="DeviceConfigResultV2.Rollback"/>, <see cref="DeviceConfigResultV2.RolledBack"/>, and
/// <see cref="DeviceConfigResultV2.LinesSent"/> and <see cref="DeviceConfigResultV2.RetainedLineCount"/> (which a returned result reports, so a workflow reads a discarded candidate as an untouched device instead of guessing from the line count). A timeout of the whole step while the lines were being sent carries the token too: the cancellation is caught
/// around the send, where the count is known (it is read first and the session is told, as for any other failure), and it is raised through
/// <see cref="NetTillerStepExecutor.CreateLoggedTimeoutFailure"/>. No rollback runs past the deadline, so none is claimed. A timeout in the guard's check, before the
/// session is open, or before the first line is not flagged: nothing was accepted.
/// </para>
/// <para>
/// The code of a deadline is decided by whether a commit can have been sent. The commit is written only after every line of the change was, so a deadline with
/// fewer lines written than the request has (in the guard's check, while the session is opened, while the lines are sent) is a plain
/// <see cref="DeviceErrorCodes.TIMEOUT"/> even when a commit was requested: nothing was committed, so the workflow must not read the device back as if a commit
/// were in flight, and the failure carries the partial token when a line had been accepted (staged in the candidate configuration of a commit-model platform,
/// where the platform keeps it). With every line written, a push that commits is <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>, as the executor reports
/// it for any timeout of an operation that may have committed.
/// </para>
/// </remarks>
/// <seealso cref="INetTillerConfigSteps"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated by the step registration factories and used as the implementation of INetTillerConfigSteps, whose methods the Workflow engine invokes reflectively, so it is not actually unused.")]
internal sealed class NetTillerConfigSteps : INetTillerConfigSteps
{
	internal const int MAX_ERROR_LINE_LENGTH = 256;

	private readonly INetTillerClient _client;
	private readonly IDeviceRunner _runner;
	private readonly NetTillerStepExecutor _executor;
	private readonly DeviceDriverRegistry _registry;

	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerConfigSteps"/> class.
	/// </summary>
	/// <param name="client">The Core client.</param>
	/// <param name="runner">The runner for multi-step flows.</param>
	/// <param name="executor">The shared executor.</param>
	/// <remarks>
	/// The driver registry is the executor's (<see cref="NetTillerStepExecutor.Registry"/>), the one the Core client uses, which tells the commit model of a device type before a
	/// session is opened.
	/// </remarks>
	public NetTillerConfigSteps(INetTillerClient client, IDeviceRunner runner, NetTillerStepExecutor executor)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(executor);

		_client = client;
		_runner = runner;
		_executor = executor;
		_registry = executor.Registry;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> or <c>request.Commands</c> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown with an <c>[NT:Code]</c> reason when the request has no line, a <see langword="null"/> line, or a blank guard command, exceeds the configured command limit, has a negative timeout, a control character in a
	/// line, a pattern that is not a valid regular expression, or a <see cref="DeviceConfigOptions.DiscardCandidateOnError"/> that cannot be honoured
	/// (<c>Unsupported</c>, before a session is opened), requests an unsupported
	/// confirmed commit, would not persist on a commit-model platform (<c>ConfigRejected</c>, before the device is changed), fails its
	/// guard precondition, cannot reach the device, does not get its commit confirmed (<c>CommitOutcomeUnknown</c>), fails while its lines are
	/// being sent (the reason then reports the rollback, see the type remarks), or is rejected and
	/// <see cref="DeviceConfigOptions.OnErrorRaiseException"/> is set.
	/// </exception>
	public async Task<DeviceConfigResultV2> SendConfigV2Async(DeviceConfigRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		NetTillerRequestValidation.RequireConfig(request, _executor.Options.MaxCommandsPerRequest);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		ConfigOptions applyOptions = BuildApplyOptions(request);
		string? deviceType = _executor.ResolveDeviceType(target);
		bool candidateDiscardedOnExit = CandidateDiscardedOnExit(target);
		bool sharedCandidate = SharesCandidate(target);
		bool sessionOpened = false;

		return await _executor.RunAsync(
			NetTillerOperations.CONFIG_SEND,
			deviceType,
			async token =>
			{
				// Before the flow: nothing is sent, the guard command does not run, and a rejection is never rolled back (the device is unchanged).
				// Request patterns are compiled first, so an invalid one is refused before a session is opened.
				NetTillerPatterns.EnsureValid(request.ErrorPattern, "error");
				NetTillerPatterns.EnsureValid(request.Guard?.SkipIfMatches, "guard skip");
				NetTillerPatterns.EnsureValid(request.Guard?.RequireMatches, "guard requirement");
				ThrowIfConfigWouldNotPersist(target, request.Commands, applyOptions);
				try
				{
					return await _runner.RunAsync(
						target,
						(operations, sessionToken) =>
						{
							sessionOpened = true;
							return ApplyAsync(operations, request, applyOptions, CommitModelDeviceType(target), candidateDiscardedOnExit, sharedCandidate, new FailureContext(NetTillerOperations.CONFIG_SEND, deviceType, target), sessionToken);
						},
						token).ConfigureAwait(false);
				}
				catch (OperationCanceledException ex) when (!sessionOpened && token.IsCancellationRequested)
				{
					// The step deadline elapsed before a session was open (waiting for the device's concurrency slot, connecting, logging in): nothing was sent, so no
					// commit was, and this is a plain timeout even when the push commits (the executor would call it an unknown commit outcome, which sends the
					// workflow to read the device back for a commit that was never issued). Once the session is open, ApplyAsync classifies its own deadline.
					throw _executor.CreateLoggedTimeoutFailure(NetTillerOperations.CONFIG_SEND, deviceType, target, commitRequested: false, ex, partiallyApplied: false);
				}
			},
			cancellationToken,
			commitRequested: applyOptions.CommitAfter,
			target: target,

			// ApplyAsync counts the lines the session wrote and reports every failure of a push that was under way itself, so what reaches the executor happened before the first
			// line (a connection that never opened, a mode that could not be entered, a refused option) and left the device alone, with two exceptions: a commit that may have been
			// applied, and a failure that nothing classifies (a defect, an exception of the runtime) once the session was open, which says nothing about what the device holds.
			// NotNeeded is a statement about the device, so it is only made when the failure itself says that nothing was sent.
			rollbackFor: info => sessionOpened && info.Kind is DeviceFailureKind.CommitOutcomeUnknown or DeviceFailureKind.Unknown
				? NetTillerRollbackOutcome.Unknown
				: NetTillerRollbackOutcome.NotNeeded).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">Thrown with an <c>[NT:Code]</c> reason when the target cannot be resolved or the configuration cannot be read.</exception>
	public async Task<DeviceConfigSnapshotV2> GetConfigV2Async(DeviceGetConfigRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		string? deviceType = _executor.ResolveDeviceType(target);

		return await _executor.RunAsync(
			NetTillerOperations.CONFIG_GET,
			deviceType,
			async token =>
			{
				long startTimestamp = _executor.TimeProvider.GetTimestamp();

				// The client normalizes and hashes the unredacted text and redacts it; what is left to do is what only a workflow history needs: scrub the configured secrets and cap the text.
				ConfigSnapshot snapshot = await _client.GetConfigAsync(target, ToCoreSource(request.Source), token).ConfigureAwait(false);
				string processed = _executor.Scrub(snapshot.Text);
				(string? capped, bool truncated) = NetTillerOutputPolicy.Cap(processed, _executor.Options.MaxConfigLength);

				return new DeviceConfigSnapshotV2(
					capped ?? string.Empty,
					snapshot.Sha256,
					request.Source,
					snapshot.IsRedacted,
					truncated,
					processed.Length,
					_executor.TimeProvider.GetElapsedTime(startTimestamp));
			},
			cancellationToken,
			target: target).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">Thrown with an <c>[NT:Code]</c> reason when the target cannot be resolved or the save fails.</exception>
	public async Task<DeviceConfigSaveResultV2> SaveConfigV2Async(DeviceConfigSaveRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		ConfigOptions options = new()
		{
			EnterConfigMode = false,
			ExitConfigMode = false,
			SaveAfter = true,
		};

		return await _executor.RunAsync(
			NetTillerOperations.CONFIG_SAVE,
			_executor.ResolveDeviceType(target),
			async token =>
			{
				// A save-only call: no lines and no configuration mode. The session saves inside SendConfigAsync and reports Saved.
				ConfigResult raw = await _client.SendConfigAsync(target, [], options, token).ConfigureAwait(false);
				return new DeviceConfigSaveResultV2(raw.Saved, raw.Duration);
			},
			cancellationToken,
			target: target).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// Thrown with an <c>[NT:Code]</c> reason when the target cannot be resolved, a confirmed commit is requested, the platform keeps
	/// uncommitted configuration per session (<c>Unsupported</c>: use the configuration push with a commit), the commit fails, or the
	/// device does not confirm it (<c>CommitOutcomeUnknown</c>), or <c>request.CommitTimeout</c> is negative (<c>Unsupported</c>).
	/// </exception>
	public async Task<DeviceConfigCommitResultV2> CommitConfigV2Async(DeviceConfigCommitRequestV2 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		NetTillerRequestValidation.RequireCommit(request);

		DeviceTarget target = _executor.ResolveTarget(request.Connection);
		ConfigOptions options = new()
		{
			CommitAfter = true,
			CommitComment = request.Comment,
			CommitTimeout = request.CommitTimeout,
		};

		return await _executor.RunAsync(
			NetTillerOperations.CONFIG_COMMIT,
			_executor.ResolveDeviceType(target),
			async token =>
			{
				ThrowIfCommitOnlyIsPointless(target);

				// A commit-only call. Unlike a save, a commit is issued in configuration mode, so the session defaults (enter configuration
				// mode, commit, leave it) apply. The session commits inside SendConfigAsync and reports Committed.
				ConfigResult raw = await _client.SendConfigAsync(target, [], options, token).ConfigureAwait(false);
				return new DeviceConfigCommitResultV2(raw.Committed, raw.Duration);
			},
			cancellationToken,
			commitRequested: true,
			target: target).ConfigureAwait(false);
	}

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

			// Rollback commands serve every platform, so a request that brings its own replaces the automatic rollback of Junos and PAN-OS.
			AutomaticRollback = request.RollbackCommands is not { Count: > 0 },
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
			driver.ThrowIfConfigWouldNotPersist(deviceType, commands, options);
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

	/// <summary>
	/// Names where a failure is logged: the operation, the device type, and the device the step addresses.
	/// </summary>
	private readonly record struct FailureContext(string Operation, string? DeviceType, DeviceTarget Target);

	/// <summary>
	/// Reports what a rejection left on the device, as far as it can be told.
	/// </summary>
	/// <param name="LineRejected">Whether a configuration line was rejected (a line is not accepted), as against a refused commit or save, which comes after every line was accepted.</param>
	/// <param name="LinesAccepted">How many lines the device still holds and that the rollback would have to undo; the rejected line does not count.</param>
	/// <param name="ReportedRetainedLineCount">What <see cref="DeviceConfigResultV2.RetainedLineCount"/> reports: the count Core established, or <see langword="null"/> when it is not known or not trusted.</param>
	/// <param name="DeviceHoldsNone">Whether lines were accepted and the device is known to hold none of them any more (a discarded candidate, an aborted FortiOS block).</param>
	/// <param name="StateUnknown">Whether what the device holds after the rejection could not be established: the driver could not tell (the count is not known; the shell may be in an unknown state too), or the refused step could not be told.</param>
	/// <param name="PositionUnknown">Whether which step the device refused could not be told, on a platform where it holds none of the lines whichever step it was.</param>
	/// <param name="Discarded">Whether the count of zero is the discard Core confirmed after a failure without a line position.</param>
	private readonly record struct RejectionOutcome(bool LineRejected, int LinesAccepted, int? ReportedRetainedLineCount, bool DeviceHoldsNone, bool StateUnknown, bool PositionUnknown = false, bool Discarded = false);

	/// <summary>
	/// Reports what the in-session rollback did.
	/// </summary>
	/// <param name="Attempted">Whether rollback lines were sent.</param>
	/// <param name="RolledBack">Whether the device accepted them and they are in effect.</param>
	/// <param name="Error">The scrubbed reason when they did not succeed, or <see langword="null"/>.</param>
	/// <param name="NothingSent">Whether the rollback was skipped because the device had accepted no configuration line, so there was nothing to undo.</param>
	/// <param name="Interrupted">Whether the step deadline cut the rollback off, so the session was left mid-command.</param>
	/// <param name="ConnectionLost">Whether the rollback was skipped because the connection to the device closed during the push, so no line can be sent to undo anything.</param>
	/// <param name="DeviceHoldsNone">Whether the rollback was skipped because the device is known to hold none of the lines it accepted (a discarded candidate, an aborted FortiOS block).</param>
	/// <param name="StateUnknown">Whether the rollback was skipped because what the device holds after the rejection could not be established.</param>
	/// <param name="CommitRefused">Whether the rejection that ended the send was a refused commit rather than a rejected line; only the wording of <paramref name="DeviceHoldsNone"/> depends on it.</param>
	/// <param name="PositionUnknown">Whether which step the device refused could not be told; only the wording of <paramref name="DeviceHoldsNone"/> depends on it.</param>
	/// <param name="Discarded">Whether the lines were discarded after a failure without a line position; only the wording of <paramref name="DeviceHoldsNone"/> depends on it.</param>
	/// <param name="DiscardRequested">Whether the rollback was skipped because the request discards the candidate on error and the discard is not confirmed.</param>
	private readonly record struct RollbackReport(bool Attempted, bool RolledBack, string? Error, bool NothingSent = false, bool Interrupted = false, bool ConnectionLost = false, bool DeviceHoldsNone = false, bool StateUnknown = false, bool CommitRefused = false, bool PositionUnknown = false, bool Discarded = false, bool DiscardRequested = false)
	{
		public static RollbackReport NotRun { get; } = new(false, false, null);

		/// <summary>
		/// Tells whether the device is back in the state it was in before the change (see <see cref="NetTillerRollbackOutcome"/>).
		/// </summary>
		/// <param name="partiallyApplied">Whether the device still holds accepted lines and no rollback is confirmed.</param>
		/// <returns>
		/// <see cref="NetTillerRollbackOutcome.RolledBack"/> when the inverse lines were sent and are in effect; <see cref="NetTillerRollbackOutcome.Unknown"/> when the device may hold part of the change
		/// (the rollback was sent and did not succeed, was cut off, or could not run, or none was requested and accepted lines remain); otherwise <see cref="NetTillerRollbackOutcome.NotNeeded"/>: the
		/// device holds none of the change (nothing was accepted, or a discard of the candidate is confirmed), or nothing failed.
		/// </returns>
		public NetTillerRollbackOutcome Outcome(bool partiallyApplied)
			=> RolledBack
				? NetTillerRollbackOutcome.RolledBack
				: Attempted || partiallyApplied ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded;
	}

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

		// A request pattern that is too expensive for the output would be evaluated again by the rollback, and time out the same way.
		bool requestPatternTimedOut = failure is not null && NetTillerPatterns.TimedOutOnRequestPattern(failure, request.ErrorPattern);

		RollbackReport rollback = RollbackReport.NotRun;
		if (failed && !requestPatternTimedOut && request.RollbackCommands is { Count: > 0 } rollbackCommands)
		{
			// Inverse lines are only safe once the device holds something to undo: a failure before the first line (entering configuration mode timed out), a rejection
			// of the first line, and a rejection after which the device holds none of the earlier lines (the candidate was discarded, the FortiOS block was aborted) all
			// leave it untouched, and "no ..." lines would remove configuration that was there before.
			if (linesAccepted < 1)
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
			else
			{
				// On a shared candidate the lines stay pending and would not be undone without a commit of their own.
				bool commitRollback = sharedCandidate && applyOptions.CommitAfter;
				rollback = await RollBackAsync(operations, request, rollbackCommands, commitRollback, commitModelDeviceType, cancellationToken).ConfigureAwait(false);
			}
		}

		// The device may hold part of the change when it still holds accepted lines (linesAccepted is what it holds after a rejection) and no rollback is confirmed; a raised failure says so in its reason.
		// A push that did not fail has nothing to undo, whatever it wrote: a success is never partial, and without a rollback or a partial change the outcome is NotNeeded.
		bool partiallyApplied = failed && linesAccepted >= 1 && !rollback.RolledBack;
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

		if (rollback.ConnectionLost)
		{
			return " The connection to the device was lost after configuration lines had been accepted, so the rollback commands could not be run and the device may hold part of the change.";
		}

		return rollback.RolledBack
			? " The rollback commands were applied."
			: $" The rollback commands did not succeed: {rollback.Error}";
	}
}
