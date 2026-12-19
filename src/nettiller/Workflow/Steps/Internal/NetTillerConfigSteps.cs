// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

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
/// request means a rejected line is not detected and the send reads as accepted). On those four platform families a send with lines, no pattern and no opt-out is refused as
/// <see cref="DeviceErrorCodes.UNSUPPORTED"/> before a connection is made, with a message that names <see cref="DeviceConfigRequestV2.ErrorPattern"/> and <see cref="DeviceConfigOptions.NoDefaultErrorPattern"/>.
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
/// failure reason that says the commit completed but a later step failed. On a platform with a shared candidate configuration (Junos, PAN-OS) a push that commits and fails before a commit of it is known to have
/// succeeded never sends or commits the rollback lines (inverse lines of a change that never went live could delete configuration that was live, and their commit would activate whatever else is pending).
/// Core discards the candidate only after a rejected line, a refusal of the write gate or a refused commit, and only where a discard is armed: by its automatic rollback (the host left it on for the driver, the send
/// leaves configuration mode, no line is a commit command and the candidate was clean before it) or by <see cref="DeviceConfigOptions.DiscardCandidateOnError"/>. Otherwise (a read timeout, a lost prompt, a closed
/// connection, a cancellation, a condition not met, a discard that was not confirmed) the lines may stay pending: the outcome is <see cref="NetTillerRollbackOutcome.Unknown"/> and
/// <see cref="DeviceConfigResultV2.RollbackAttempted"/> is <see langword="false"/>. A refusal of the write gate reads the same way, because the step is not told whether Core discarded. After a commit that succeeded
/// (a result that reports the commit and a failure) the rollback lines of a push that commits are committed too, so that they are in effect; a refused or unconfirmed commit of them is
/// <see cref="NetTillerRollbackOutcome.Unknown"/>. When the device accepted a commit line in the middle of the lines of the push and the push then failed, none is sent: the lines before that commit are live, the ones
/// after it are not, and the rollback lines are written for the whole change, so the outcome is <see cref="NetTillerRollbackOutcome.Unknown"/>. A commit line that is the last line of the push keeps the rollback, and one
/// that was refused, or whose reply did not arrive, does not count. On every other commit-model platform they are sent without a commit, so they only reach the candidate configuration; a rollback there is reported as
/// not rolled back, with the reason, so a result never claims a rollback that is not in effect.
/// </para>
/// <para>
/// <see cref="DeviceConfigOptions.DiscardCandidateOnError"/> is passed to Core as <see cref="ConfigOptions.DiscardCandidateOnError"/> (never to the rollback's own send). A request that sets it without
/// <see cref="DeviceConfigOptions.CommitAfter"/>, with <see cref="DeviceConfigOptions.StayInConfigMode"/>, or without an <c>ErrorPattern</c> is refused with
/// <see cref="DeviceErrorCodes.UNSUPPORTED"/> before a session is opened, and so is one for a device type that cannot discard its candidate (Core decides that). A candidate that already holds
/// uncommitted changes makes Core refuse the send after it connected but before the first line (<see cref="DeviceSession.ConfigLinesSent"/> is zero): <see cref="DeviceErrorCodes.UNSUPPORTED"/>,
/// with no rollback, and the message never quotes what is pending. No rollback line is sent for a request that sets the flag, also when the discard could not be confirmed.
/// </para>
/// <para>
/// Automatic rollback. Core can discard the lines of a failed push that commits on Junos and PAN-OS by itself (<see cref="ConfigOptions.AutomaticRollback"/>, which a host can turn off per driver), in the cases above.
/// The step leaves it on for every request, <c>RollbackCommands</c> included: those serve the platforms whose lines are live and the failure after a commit that succeeded, not a failure before it.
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
internal sealed partial class NetTillerConfigSteps : INetTillerConfigSteps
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

		// The key is read before the target is resolved and before any session exists, so a worker without one refuses the request before the device is contacted.
		byte[]? hashKey = request.KeyedHash ? NetTillerRequestValidation.RequireConfigHashKey(_executor.Options) : null;
		try
		{
			DeviceTarget target = _executor.ResolveTarget(request.Connection);
			string? deviceType = _executor.ResolveDeviceType(target);

			return await _executor.RunAsync(
				NetTillerOperations.CONFIG_GET,
				deviceType,
				async token =>
				{
					long startTimestamp = _executor.TimeProvider.GetTimestamp();

					// The client normalizes and hashes the unredacted text and redacts it; what is left to do is what only a workflow history needs: scrub the configured secrets and cap the text.
					ConfigSnapshot snapshot = hashKey is null
						? await _client.GetConfigAsync(target, ToCoreSource(request.Source), token).ConfigureAwait(false)
						: await _client.GetConfigAsync(target, ToCoreSource(request.Source), new ConfigRetrievalOptions { KeyedHash = true, HashKey = hashKey }, token).ConfigureAwait(false);
					string processed = _executor.Scrub(snapshot.Text);
					(string? capped, bool truncated) = NetTillerOutputPolicy.Cap(processed, _executor.Options.MaxConfigLength);

					return new DeviceConfigSnapshotV2(
						capped ?? string.Empty,
						snapshot.Sha256,
						request.Source,
						snapshot.IsRedacted,
						truncated,
						processed.Length,
						_executor.TimeProvider.GetElapsedTime(startTimestamp))
					{
						KeyedHash = snapshot.IsKeyedHash,
					};
				},
				cancellationToken,
				target: target).ConfigureAwait(false);
		}
		finally
		{
			if (hashKey is not null)
			{
				CryptographicOperations.ZeroMemory(hashKey);
			}
		}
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
	/// <param name="PendingInSharedCandidate">Whether the rollback was skipped because the push failed on a shared candidate before any commit of it is known to have succeeded, and no discard of its lines is known, so the lines the device accepted may still be pending there.</param>
	/// <param name="CommittedPartway">Whether the rollback was skipped because a commit line in the middle of the push made only part of the change live on a shared candidate.</param>
	private readonly record struct RollbackReport(bool Attempted, bool RolledBack, string? Error, bool NothingSent = false, bool Interrupted = false, bool ConnectionLost = false, bool DeviceHoldsNone = false, bool StateUnknown = false, bool CommitRefused = false, bool PositionUnknown = false, bool Discarded = false, bool DiscardRequested = false, bool PendingInSharedCandidate = false, bool CommittedPartway = false)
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
}
