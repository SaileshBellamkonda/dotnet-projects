// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request to push configuration lines to a network device.
/// </summary>
/// <param name="Commands">The configuration lines to send, in order. The list is bounded by the worker's configured maximum.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The activity enters configuration mode, sends <see cref="Commands"/>, and exits configuration mode, using the
/// device type's own mode handling. A DTFx retry re-runs the activity, so a push should be made safe to repeat with
/// <see cref="Guard"/>: the check runs first and the push is skipped when the device is already in the desired state.
/// </para>
/// <para>
/// <see cref="Commands"/>, <see cref="RollbackCommands"/>, and the guard are persisted verbatim in the DTFx orchestration
/// history. Never put secrets (passwords, keys, community strings) in them.
/// </para>
/// </remarks>
/// <seealso cref="DeviceConfigResultV2"/>
/// <seealso cref="DeviceConfigOptions"/>
/// <seealso cref="DeviceConfigGuardV2"/>
public sealed record DeviceConfigRequestV2(IReadOnlyList<string> Commands, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets or sets flags controlling saving, committing, output capture, and failure behavior.
	/// </summary>
	/// <value>A <see cref="DeviceConfigOptions"/> value. Defaults to <see cref="DeviceConfigOptions.None"/>.</value>
	public DeviceConfigOptions Options { get; init; } = DeviceConfigOptions.None;

	/// <summary>
	/// Gets or sets the check that runs before the push so that a retry is safe.
	/// </summary>
	/// <value>A <see cref="DeviceConfigGuardV2"/>, or <see langword="null"/> to push unconditionally.</value>
	public DeviceConfigGuardV2? Guard { get; init; }

	/// <summary>
	/// Gets or sets a regular expression that marks a configuration line as rejected when it matches the device output.
	/// </summary>
	/// <value>
	/// A regular expression, or <see langword="null"/> or empty (the worker treats the two alike here) to use the device type driver's own default pattern
	/// (<c>DeviceDriver.DefaultErrorPattern</c> in Core) on both the push and its in-session rollback. Most built-in drivers now have one; four platform families whose
	/// replies cannot be bound reliably still have none (the <c>linux</c>, <c>generic</c>, <c>generic_termserver</c>, and <c>terminal_server</c> device types):
	/// a request with lines to such a device type, with no pattern here and without <see cref="DeviceConfigOptions.NoDefaultErrorPattern"/> in <see cref="Options"/>, is refused
	/// as <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried) before a line is sent, because a rejected line could not be detected and would be reported as accepted.
	/// </value>
	/// <remarks>
	/// <para>
	/// Supply a pattern of your own to override the driver default, or to add detection on a platform that has none (for example
	/// <c>^% (Invalid|Incomplete|Ambiguous)</c> on IOS). It is required with <see cref="DeviceConfigOptions.DiscardCandidateOnError"/>, which is refused without one and
	/// does not fall back to the driver default for a discard. The rollback lines are sent with the same pattern.
	/// </para>
	/// <para>
	/// This property has no opt-out value of its own: <see langword="null"/> and empty both ask for the driver default. To turn detection off entirely (the previous
	/// behavior, where a rejected line is reported as accepted unless this property names a pattern), set <see cref="DeviceConfigOptions.NoDefaultErrorPattern"/> on
	/// <see cref="Options"/> instead.
	/// </para>
	/// </remarks>
	public string? ErrorPattern { get; init; }

	/// <summary>
	/// Gets or sets the maximum time to wait while sending configuration.
	/// </summary>
	/// <value>A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> to use the worker's configured configuration read timeout. <see cref="TimeSpan.Zero"/> waits without a limit.</value>
	/// <remarks>A negative value (which includes <see cref="Timeout.InfiniteTimeSpan"/>) is rejected before a session is opened, with <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried), so nothing is sent.</remarks>
	public TimeSpan? ReadTimeout { get; init; }

	/// <summary>
	/// Gets or sets a comment recorded with the commit, on platforms with a commit model.
	/// </summary>
	/// <value>A comment, or <see langword="null"/> for none.</value>
	public string? CommitComment { get; init; }

	/// <summary>
	/// Gets or sets configuration lines that undo the push, sent when the device rejects it or the push fails part-way.
	/// </summary>
	/// <value>The rollback lines, or <see langword="null"/> for no rollback.</value>
	/// <remarks>
	/// Rollback is best effort: it runs only for failures raised while the push was in progress (a rejected line, a read
	/// timeout, a lost prompt, a failure to leave configuration mode), and only once the device had accepted at least one configuration line, not for failures to connect or to enter
	/// configuration mode, and not when the very first line was rejected (inverse lines sent to an untouched device could remove configuration
	/// that was already there), nor when the device is known to hold none of the lines it accepted before a rejected one (the candidate was discarded with
	/// <see cref="DeviceConfigOptions.DiscardCandidateOnError"/>, or FortiOS dropped its open block: <see cref="DeviceConfigResultV2.RetainedLineCount"/> is <c>0</c>), nor when the device state after
	/// the rejection could not be established. The list is sent whole whenever it runs (it is never trimmed to the lines the device holds), so it must be safe to run when only a
	/// prefix of the change is on the device, for example idempotent <c>no</c>, <c>unset</c> or <c>delete</c> forms. It is not attempted over a connection that closed in the middle of the push (nothing can be sent), and the failure then says that the device
	/// may hold part of the change. Its outcome is
	/// reported by <see cref="DeviceConfigResultV2.RolledBack"/> and <see cref="DeviceConfigResultV2.RollbackAttempted"/> in a returned
	/// result, and by a <c>[NT:Rollback=RolledBack]</c>, <c>[NT:Rollback=Unknown]</c> or <c>[NT:Rollback=Failed]</c> token in the reason of a failure the activity raises after it ran
	/// (see <see cref="NetTillerRollbackOutcome"/> and <see cref="NetTillerFailure.GetRollbackOutcome"/>); a raised failure after which the device may hold part of the change also carries a
	/// <c>[NT:Partial=Yes]</c> token (see <see cref="NetTillerFailure.IsPartiallyApplied"/>). The rollback shares the activity's overall timeout: when
	/// that elapses first, the original failure is still reported, with the rollback marked as not finished. On Junos and PAN-OS a push that commits and fails before any commit of it is known to have succeeded
	/// never sends or commits the rollback lines: inverse lines of a change that never went live could delete configuration that was live, and their commit would activate whatever else is pending in the shared
	/// candidate. Core discards the candidate (<c>ConfigOptions.AutomaticRollback</c>), whether or not the request has rollback lines, only after a rejected line, a refusal of the write gate or a refused commit, and
	/// only where the host left the automatic rollback on for the driver, the request does not set <see cref="DeviceConfigOptions.StayInConfigMode"/>, no line is a commit command and the candidate was clean before
	/// the send. After a confirmed discard for a rejected line or a refused commit there is nothing to undo. Otherwise (a read timeout, a lost prompt, a closed connection, a cancellation, one of those conditions not
	/// met, a discard that was not confirmed) the lines may stay pending in the shared candidate and the outcome is <see cref="NetTillerRollbackOutcome.Unknown"/>: read the candidate and discard it. A refusal of the
	/// write gate reads as <see cref="NetTillerRollbackOutcome.Unknown"/> as well, because the activity is not told whether Core discarded. On a shared candidate the rollback lines run only after a commit that succeeded,
	/// and are then committed. They also run on the platforms whose lines are live (no candidate configuration). A push that fails after the device accepted a commit line in the middle of its lines runs none of them either:
	/// the lines before that commit stay live, the rollback lines are written for the whole change, and the outcome is <see cref="NetTillerRollbackOutcome.Unknown"/>. With
	/// <see cref="DeviceConfigOptions.DiscardCandidateOnError"/> the request arms the discard itself and no rollback line is sent.
	/// </remarks>
	public IReadOnlyList<string>? RollbackCommands { get; init; }

	/// <summary>
	/// Gets or sets the confirmed-commit timeout, in minutes, on platforms that support confirmed commits.
	/// </summary>
	/// <value>
	/// The timeout in minutes, or <see langword="null"/> for an ordinary commit. Reserved: a non-<see langword="null"/>
	/// value currently fails with <see cref="DeviceErrorCodes.UNSUPPORTED"/>.
	/// </value>
	public int? ConfirmedCommitMinutes { get; init; }

	/// <summary>
	/// Gets or sets whether the send is refused before its first line when the configuration could not be saved afterwards, because the device type persists configuration by a commit and has no save command (IOS-XR, Junos, PAN-OS).
	/// </summary>
	/// <value><see langword="true"/> for a caller that saves in a later call, as a configuration push with <see cref="ConfigPushSaveMode.Save"/> does; the default is <see langword="false"/>, which a request persisted without the member has.</value>
	/// <remarks>
	/// Asked only of a send that commits (<see cref="DeviceConfigOptions.CommitAfter"/>), and answered by the session, so it holds for the device type that the session runs on. The refusal is <see cref="DeviceErrorCodes.UNSUPPORTED"/>: no line is written and nothing is
	/// committed. It comes after the <see cref="Guard"/>, which only reads, so a send that the guard skips is not refused. It sends no save itself. The session is asked by a dry run of this send with the save, so where the device type has a save command the session write gate is asked about the whole send, the save included, before the first line, and a gate that refuses the save refuses the send. It has no effect on a send that does not commit. A worker that predates the member ignores it.
	/// </remarks>
	public bool RequireSaveSupport { get; init; }

	/// <summary>
	/// Gets or sets the maximum time to wait for the device to finish the commit, on platforms with a commit model.
	/// </summary>
	/// <value>
	/// A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> for the driver default (120 seconds). Applies only when
	/// <see cref="DeviceConfigOptions.CommitAfter"/> is set; <see cref="TimeSpan.Zero"/> waits without a limit, leaving the
	/// worker's activity timeout as the only bound.
	/// </value>
	/// <remarks>
	/// When the device does not report the outcome in time, or a pattern that reads or judges its reply runs out of match time, the activity fails with <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>,
	/// not <see cref="DeviceErrorCodes.TIMEOUT"/>: the commit may still complete. Raise this value for large configurations, and keep
	/// it below the worker's activity timeout; when the activity timeout elapses first, once every line was written, the failure is also
	/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/> (a timeout before the last line, or in the guard's check, cannot have committed anything and is
	/// <see cref="DeviceErrorCodes.TIMEOUT"/>). A negative value is rejected before a session is opened, with
	/// <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried), so nothing is sent; the push orchestration refuses it earlier still, in its input
	/// validation, before any activity is scheduled.
	/// </remarks>
	public TimeSpan? CommitTimeout { get; init; }
}
