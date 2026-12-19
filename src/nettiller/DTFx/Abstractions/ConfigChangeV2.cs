// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Describes a configuration change and how to apply it safely.
/// </summary>
/// <param name="Commands">The configuration lines to apply, in order.</param>
/// <remarks>
/// <para>
/// Every line is persisted verbatim in the DTFx orchestration history, so never put a secret in a command.
/// </para>
/// <para>
/// The push is <em>guarded</em> (skipped when already applied), <em>backed up</em> (the configuration and its hash are
/// read first), <em>applied</em> without saving, <em>verified</em>, rolled back when verification fails, and saved only
/// when it verified.
/// </para>
/// <para>
/// <b>Commit-model platforms</b> (IOS-XR, Junos, PAN-OS, VyOS, Huawei VRPv8, Nokia SR Linux) apply a change only when it is committed, and the
/// push orchestrations cannot see which platform a device is. Set <see cref="CommitAfter"/> for them: the change is then sent and
/// committed in one session, verification reads the committed configuration, and a failed verification is undone by sending the
/// rollback lines as a separate commit (the change is already committed by then). A push without <see cref="CommitAfter"/> to such
/// a platform fails before the device is changed with <see cref="DeviceErrorCodes.CONFIG_REJECTED"/>.
/// </para>
/// <para>
/// Saving is chosen with <see cref="SaveMode"/>, per platform: IOS-XR, Junos, and PAN-OS have no save command, because the commit
/// persists the change, so use <see cref="ConfigPushSaveMode.None"/> there (or <see cref="ConfigPushSaveMode.SaveIfSupported"/> in a
/// fleet that mixes platforms); VyOS, Huawei VRPv8, and Nokia SR Linux have a save command and need <see cref="ConfigPushSaveMode.Save"/> to persist
/// the change across a reload; platforms without a commit model use <see cref="ConfigPushSaveMode.Save"/>. The default
/// (<see cref="ConfigPushSaveMode.Save"/>) is refused on IOS-XR, Junos, and PAN-OS before the first line is written; on another device type without a save command it fails after the change is applied and verified.
/// The canary device of a fleet push reports either before the rest of the fleet is touched.
/// </para>
/// <para>
/// A commit that the device does not confirm (<see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>) is never retried and never rolled
/// back blindly: the orchestration reads the device back (the configuration hash against the one read before the change, and the
/// verification) for up to <see cref="CommitReconcileTimeout"/>, and ends as <see cref="ConfigPushOutcome.Applied"/> (the
/// verification passes), <see cref="ConfigPushOutcome.NotApplied"/> (the configuration still equals the one read before the change),
/// or <see cref="ConfigPushOutcome.Unknown"/> (anything else, which needs an operator). The read-back is strongest with
/// <see cref="BackupBeforeChange"/> and a <see cref="Verify"/> that the configuration before the change would not pass; without a
/// backup <see cref="ConfigPushOutcome.NotApplied"/> cannot be proven, and without a verification
/// <see cref="ConfigPushOutcome.Applied"/> cannot, and those cases end as <see cref="ConfigPushOutcome.Unknown"/>.
/// </para>
/// </remarks>
public sealed record ConfigChangeV2(IReadOnlyList<string> Commands)
{
	/// <summary>
	/// Gets or sets the check that decides whether the change is already in place or may be applied.
	/// </summary>
	/// <value>
	/// A guard, or <see langword="null"/> for none. The guard is also enforced inside the applying session. Its patterns are
	/// evaluated by the orchestration with the linear-time regular expression engine, so backreferences, lookarounds, atomic
	/// groups, balancing groups, and conditionals are not supported and fail the orchestration before anything is scheduled.
	/// </value>
	public DeviceConfigGuardV2? Guard { get; init; }

	/// <summary>
	/// Gets or sets how to prove that the change took effect.
	/// </summary>
	/// <value>A verification, or <see langword="null"/> to skip verification.</value>
	public ConfigVerifyV2? Verify { get; init; }

	/// <summary>
	/// Gets or sets the lines that undo the change.
	/// </summary>
	/// <value>
	/// Rollback lines, or <see langword="null"/> for none. They run in the applying session when a line is rejected (or the push fails
	/// after at least one line was sent) and the device holds at least one of the lines it accepted (not after a rejected first line, and not when the worker reports that the
	/// device holds none of them: <see cref="DeviceConfigResultV2.RetainedLineCount"/> of <c>0</c>), and in
	/// a new session when verification fails. With <see cref="CommitAfter"/> the rollback in the new session is committed too
	/// (the change is already committed when verification fails). On Junos and PAN-OS these lines are neither sent nor committed when the applying session fails before a commit of the change is known to have succeeded. Core discards the candidate there only after
	/// a rejected line, a refusal of the write gate or a refused commit, and only where its automatic rollback applied to the send (see <see cref="DeviceConfigRequestV2.RollbackCommands"/>); otherwise the lines may
	/// stay pending and the outcome is unknown. After a commit that succeeded they run in the applying session and are committed. A push that fails after the device accepted a commit line in the middle of its lines runs none: those earlier lines stay live and the outcome is unknown. On the other commit-model
	/// platforms the rollback in the applying session only cleans the uncommitted candidate configuration and is reported as not rolled back. The list is sent whole whenever it runs (it is never trimmed to the lines the
	/// device holds), so it must be safe to run when only a prefix of the change is on the device, for example idempotent <c>no</c>, <c>unset</c> or <c>delete</c> forms.
	/// </value>
	public IReadOnlyList<string>? RollbackCommands { get; init; }

	/// <summary>
	/// Gets or sets what to do once the change is verified.
	/// </summary>
	/// <value>
	/// A <see cref="ConfigPushSaveMode"/>. Defaults to <see cref="ConfigPushSaveMode.Save"/>. Choose it per platform when
	/// <see cref="CommitAfter"/> is set (see the remarks of <see cref="ConfigChangeV2"/>).
	/// </value>
	public ConfigPushSaveMode SaveMode { get; init; } = ConfigPushSaveMode.Save;

	/// <summary>
	/// Gets or sets whether the device's configuration is read before the change.
	/// </summary>
	/// <value>
	/// <see langword="true"/> (the default) reads it first, records its hash, and fails the push if it cannot be read.
	/// </value>
	public bool BackupBeforeChange { get; init; } = true;

	/// <summary>
	/// Gets or sets whether the device's configuration hash is read after the change, on a best-effort basis.
	/// </summary>
	/// <value><see langword="true"/> (the default) to record the after hash; a failure to read it never fails the push.</value>
	public bool CaptureAfterChange { get; init; } = true;

	/// <summary>
	/// Gets or sets a regular expression that marks a configuration line as rejected when it matches the device's response.
	/// </summary>
	/// <value>
	/// A regular expression; <see langword="null"/> or empty uses the resolved device type's own default pattern, when it has one
	/// (a platform with no built-in default, that is <c>linux</c>, <c>generic</c>, <c>generic_termserver</c>, <c>terminal_server</c>
	/// , needs a pattern of your own, or <see cref="NoDefaultErrorPattern"/>: a push to it with neither is refused as <c>[NT:Unsupported]</c> before a line is sent, and the rollback is not needed), the same as <see cref="DeviceConfigRequestV2.ErrorPattern"/>
	/// (unlike the Core <c>ConfigOptions.ErrorPattern</c>, where an explicit empty string turns detection off). Use
	/// <see cref="NoDefaultErrorPattern"/> to opt out of the default for this push.
	/// </value>
	public string? ErrorPattern { get; init; }

	/// <summary>
	/// Gets or sets whether the device type's default <see cref="ErrorPattern"/> is skipped for this push.
	/// </summary>
	/// <value>
	/// <see langword="false"/> (the default) detects a rejected line with the resolved device type's own default pattern when
	/// <see cref="ErrorPattern"/> names none. <see langword="true"/> turns that detection off for this push and its in-session
	/// rollback &#8212; the <see cref="ConfigChangeV2"/> equivalent of <c>DeviceConfigOptions.NoDefaultErrorPattern</c> on
	/// <see cref="DeviceConfigRequestV2"/>. Has no effect when <see cref="ErrorPattern"/> is set: an explicit pattern always wins. It is the way to push to a platform with no default
	/// pattern (<c>linux</c>, <c>generic</c>, <c>generic_termserver</c>, <c>terminal_server</c>) without a pattern of your own: the push is otherwise refused before a line is sent, and
	/// when set it reaches both the apply request and the in-session rollback request.
	/// </value>
	public bool NoDefaultErrorPattern { get; init; }

	/// <summary>
	/// Gets or sets the maximum time to wait for each configuration line's response.
	/// </summary>
	/// <value>A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS"/> milliseconds, or <see langword="null"/> to use the worker's configured read timeout. <see cref="TimeSpan.Zero"/> waits without a limit.</value>
	/// <remarks>A negative value (which includes <see cref="Timeout.InfiniteTimeSpan"/>) is rejected: the push orchestration refuses it before any activity is scheduled, and the applying activity refuses it as well with <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried), so nothing is sent.</remarks>
	public TimeSpan? ReadTimeout { get; init; }

	/// <summary>
	/// Gets or sets whether the change is committed, on platforms with a commit model.
	/// </summary>
	/// <value>
	/// <see langword="true"/> sends and commits the change in one session, and commits the rollback when verification fails. Defaults to
	/// <see langword="false"/>, which is the behavior of every push that predates this option. Required for IOS-XR, Junos, PAN-OS, VyOS,
	/// Huawei VRPv8, and Nokia SR Linux, and rejected by a platform without a commit model with <see cref="DeviceErrorCodes.UNSUPPORTED"/>.
	/// </value>
	public bool CommitAfter { get; init; }

	/// <summary>
	/// Gets or sets the maximum time to wait for the device to finish each commit (the change's and the rollback's).
	/// </summary>
	/// <value>
	/// A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS"/> milliseconds, or <see langword="null"/> for the driver
	/// default (120 seconds). Applies only when <see cref="CommitAfter"/> is set; <see cref="TimeSpan.Zero"/> waits without a limit, leaving the worker's activity timeout as the
	/// only bound. See <see cref="DeviceConfigRequestV2.CommitTimeout"/>.
	/// </value>
	/// <remarks>A negative value is rejected: the push orchestration refuses it before any activity is scheduled, and the applying activity refuses it as well with <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried), so nothing is sent.</remarks>
	public TimeSpan? CommitTimeout { get; init; }

	/// <summary>
	/// Gets or sets how long the orchestration reads the device back after a commit that the device did not confirm, before it decides.
	/// </summary>
	/// <value>
	/// A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_TIMER_DAYS"/> days. Defaults to 60 seconds. Applies only when <see cref="CommitAfter"/> is set. The device is read
	/// on the polling schedule of <see cref="Verify"/> (an interval of 5 seconds that grows by 1.5 up to 30 seconds when there is no
	/// verification), with a durable timer between reads. Time is what protects against a commit that is still running: a device that
	/// still shows its pre-change configuration when the window ends is reported as <see cref="ConfigPushOutcome.NotApplied"/>, so raise
	/// this value above the time the slowest commit of the platform can take after <see cref="CommitTimeout"/>.
	/// </value>
	public TimeSpan CommitReconcileTimeout { get; init; } = TimeSpan.FromSeconds(60);
}
