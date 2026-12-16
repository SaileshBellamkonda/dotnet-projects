// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of the <see cref="NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME"/> orchestration.
/// </summary>
/// <param name="DeviceName">The <see cref="DeviceTargetV2.Name"/> of the device.</param>
/// <param name="Outcome">What the push did to the device.</param>
/// <remarks>
/// <para>
/// The output of the configuration push orchestration, and the per-device result that the fleet push collects. A device-level failure is reported through
/// <see cref="ConfigPushOutcome"/> and <see cref="ErrorCode"/> instead of faulting the orchestration; <see cref="Error"/> is short, bounded, and never contains device
/// output.
/// </para>
/// <para>
/// The flags separate states that a caller must not conflate. <see cref="ChangeApplied"/> means the complete change is in effect and was not rolled back, and it is never
/// <see langword="true"/> for a partial change; <see cref="PartiallyApplied"/> says the device may hold only some of the lines, or that a rollback is unconfirmed. A <see cref="ConfigPushOutcome.Failed"/>
/// push can leave either marker, and the <see cref="Error"/> of both starts with the advice to read the device before anything is sent to it again: <see cref="ChangeApplied"/> when the complete change is still on the
/// device (a verification that never passed for a change without rollback lines, a rollback that failed, a save that failed), <see cref="PartiallyApplied"/> when only part of it may be there.
/// <see cref="Committed"/> and <see cref="CommitReconciled"/> describe platforms with a commit model, and <see cref="Saved"/> and <see cref="SaveUnsupported"/> the persistence step.
/// <see cref="BeforeSha256"/> and <see cref="AfterSha256"/> are the hashes of the configuration read around the change and are the evidence to compare in a later run.
/// </para>
/// </remarks>
public sealed record ConfigPushResultV2(string DeviceName, ConfigPushOutcome Outcome) : BaseResult
{
	/// <summary>
	/// Gets or sets the <see cref="DeviceErrorCodes"/> value describing why the push did not apply.
	/// </summary>
	/// <value>
	/// A code for <see cref="ConfigPushOutcome.RolledBack"/>, <see cref="ConfigPushOutcome.Failed"/>, <see cref="ConfigPushOutcome.NotApplied"/>,
	/// and <see cref="ConfigPushOutcome.Unknown"/> (the last two carry <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>), otherwise
	/// <see langword="null"/>.
	/// </value>
	public string? ErrorCode { get; init; }

	/// <summary>
	/// Gets or sets a short, bounded description of the failure. It never contains device output.
	/// </summary>
	/// <value>A message, or <see langword="null"/> when there was no failure.</value>
	public string? Error { get; init; }

	/// <summary>
	/// Gets or sets the hash of the configuration read before the change.
	/// </summary>
	/// <value>An upper-case hex SHA-256, or <see langword="null"/> when no backup was taken.</value>
	public string? BeforeSha256 { get; init; }

	/// <summary>
	/// Gets or sets the hash of the configuration read after the change, or after the rollback.
	/// </summary>
	/// <value>An upper-case hex SHA-256, or <see langword="null"/> when it was not captured.</value>
	/// <remarks>
	/// It is read only when the applying step ran, so it is <see langword="null"/> for a push that ended at its guard check. For
	/// <see cref="ConfigPushOutcome.AlreadyApplied"/> it is set only when the applying session's own guard found the change (after a guard check whose output was cut), and
	/// then it is the evidence that tells the change's origin: equal to <see cref="BeforeSha256"/> means the change was there before the push.
	/// </remarks>
	public string? AfterSha256 { get; init; }

	/// <summary>
	/// Gets or sets whether the change is in the device's running configuration.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when the change was applied and not rolled back. That includes a <see cref="ConfigPushOutcome.Failed"/> push that left the complete change on the device (a verification that never
	/// passed for a change without rollback lines, a rollback that failed, a save that failed); the <see cref="Error"/> then starts with the advice to read the device before anything is sent to it again.
	/// It is <see langword="false"/> for <see cref="ConfigPushOutcome.Unknown"/>: the change may be in effect, but it was not confirmed.
	/// </value>
	public bool ChangeApplied { get; init; }

	/// <summary>
	/// Gets or sets whether the device may hold part of the change although <see cref="ChangeApplied"/> is <see langword="false"/>.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when the device may hold part of the change, that is, it accepted lines, still holds them, and no rollback is confirmed: a line was
	/// rejected after earlier lines had been sent (or the worker did not report how many, and did not report that the device holds none of them:
	/// <see cref="DeviceConfigResultV2.RetainedLineCount"/> of <c>0</c> makes it <see langword="false"/>), or the applying activity failed once its lines were
	/// being sent (a read timeout, a lost prompt, a connection that closed between two lines, a failure to leave configuration mode, a rejection it raised, a
	/// rollback that the activity timeout cut off) and says so in the reason of its failure (<see cref="NetTillerFailure.IsPartiallyApplied"/>). The lines may still be on the device: live on a platform without a
	/// commit model, staged in the candidate configuration on a platform with one. On a platform that discards an uncommitted candidate when the session leaves
	/// configuration mode (IOS-XR, VyOS, Huawei VRPv8, and Nokia SR Linux) a rejected line or a refused commit leaves nothing behind, because the lines went into a candidate that is
	/// gone: the worker then reports that the device holds none of them (<see cref="DeviceConfigResultV2.RetainedLineCount"/> of <c>0</c>), and the flag is <see langword="false"/>;
	/// the exception is a push that has a commit line among its own lines, whose earlier lines are live once it has run, and is flagged as on any other platform.
	/// <see langword="false"/> otherwise,
	/// including when the rejected line was the first one sent (nothing was accepted), when the worker reports that the device holds none of the lines it accepted
	/// (a discarded candidate, a FortiOS block that was aborted), when the push was rolled back, and for every ending that
	/// does not follow such a failure.
	/// </value>
	/// <remarks>
	/// <see cref="ChangeApplied"/> keeps meaning "the complete change is in effect and was not rolled back", so it never turns
	/// <see langword="true"/> for a partial change; this flag says the device may hold only part of the change, or that a rollback is unconfirmed. A device whose complete change is still on it after a
	/// <see cref="ConfigPushOutcome.Failed"/> push (<see cref="ChangeApplied"/> is <see langword="true"/> and this flag is <see langword="false"/>) is not in its pre-change state either, and the <see cref="Error"/> of that push
	/// starts with the same advice. Read the device
	/// (the backup hash <see cref="BeforeSha256"/> is the reference) before sending anything again. A timeout of the whole activity while the lines
	/// were being sent is flagged like any other failure of the push (the worker reads the count of lines sent when the deadline cuts the send off), unless no
	/// line had been accepted. When the push commits, that holds while a line was still to be written: the commit is written after the last line, so nothing was
	/// committed, and the push ends as <see cref="ConfigPushOutcome.Failed"/> with <see cref="DeviceErrorCodes.TIMEOUT"/>. A deadline after every line was written may have
	/// cut the commit itself, and goes to the read-back as <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>. A timeout elsewhere (in the guard's check, before a
	/// session is open, in a verification, in a standalone commit) is not a push failure and is not flagged.
	/// The absence of the flag is not a statement that the device is untouched for a failure of a worker that predates the token.
	/// </remarks>
	public bool PartiallyApplied { get; init; }

	/// <summary>
	/// Gets or sets whether the running configuration was persisted after the change.
	/// </summary>
	/// <value><see langword="true"/> when the save step succeeded.</value>
	public bool Saved { get; init; }

	/// <summary>
	/// Gets or sets whether rollback commands ran, in the applying session or afterwards.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when a rollback was attempted. For the applying session it is read from the activity's own report: the
	/// result's <see cref="DeviceConfigResultV2.RollbackAttempted"/> after a rejected line, and the <c>[NT:Rollback=...]</c> token of the failure
	/// after a failure raised while the lines were being sent (see <see cref="NetTillerFailure.GetRollbackOutcome"/>). A failure before the
	/// first line was sent gets no rollback, and reports <see langword="false"/>.
	/// </value>
	public bool RollbackAttempted { get; init; }

	/// <summary>
	/// Gets or sets how many times verification ran.
	/// </summary>
	/// <value>A count; zero when there was no verification.</value>
	public int VerifyAttempts { get; init; }

	/// <summary>
	/// Gets or sets whether the change was committed on the device, on platforms with a commit model.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when the device confirmed the commit of the change, or reading the device back proved the commit took effect,
	/// even when a later rollback undid it; <see langword="false"/> when no commit was requested, or the commit of the change was not
	/// confirmed (<see cref="ConfigPushOutcome.NotApplied"/>, and <see cref="ConfigPushOutcome.Unknown"/> after an unconfirmed commit of
	/// the change, which may still have happened). On IOS-XR, Junos, and PAN-OS a committed change is persistent, so <see cref="Saved"/>
	/// stays <see langword="false"/> there.
	/// </value>
	public bool Committed { get; init; }

	/// <summary>
	/// Gets or sets whether the device did not confirm the commit, so the orchestration read the device back to decide the outcome.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when a commit (of the change or of the rollback) ended with
	/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>; see <see cref="ConfigPushOutcome.NotApplied"/> and
	/// <see cref="ConfigPushOutcome.Unknown"/>.
	/// </value>
	public bool CommitReconciled { get; init; }

	/// <summary>
	/// Gets or sets whether a requested save was not possible because the device type has no save command.
	/// </summary>
	/// <value>
	/// <see langword="true"/> only for <see cref="ConfigPushSaveMode.SaveIfSupported"/> when the save was unsupported; the push still
	/// ended as <see cref="ConfigPushOutcome.Applied"/> and <see cref="Saved"/> is <see langword="false"/>.
	/// </value>
	public bool SaveUnsupported { get; init; }
}
