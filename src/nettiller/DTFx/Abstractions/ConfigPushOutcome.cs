// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Identifies what a configuration push did to a device.
/// </summary>
/// <remarks>
/// <para>
/// The value of <see cref="ConfigPushResultV2.Outcome"/>. <see cref="Applied"/> and <see cref="AlreadyApplied"/> are the successes: a canary device of a fleet push that
/// ends in any other value halts the rollout. The other values say what state the device is in and what may follow: <see cref="RolledBack"/> (restored to its pre-change
/// state), <see cref="Failed"/> (see <see cref="ConfigPushResultV2.ChangeApplied"/> and <see cref="ConfigPushResultV2.PartiallyApplied"/>), <see cref="NotApplied"/> (proven unchanged after a commit that was not
/// confirmed), and <see cref="Unknown"/> (needs an operator's review, and is neither retried nor rolled back). Each member documents the follow-up it requires.
/// </para>
/// </remarks>
public enum ConfigPushOutcome
{
	/// <summary>The change was applied and, when a verification was supplied, verified.</summary>
	Applied = 0,

	/// <summary>The guard found the change already in place, so this push changed nothing.</summary>
	/// <remarks>
	/// <para>
	/// Nothing was verified, saved, or rolled back, <see cref="ConfigPushResultV2.ChangeApplied"/> is <see langword="false"/>, and <see cref="ConfigPushResultV2.Committed"/>
	/// is <see langword="false"/>. Usually the orchestration's own guard check read the whole output and found the change: the device held it before the push began, and
	/// <see cref="ConfigPushResultV2.AfterSha256"/> is <see langword="null"/> because the apply step never ran.
	/// </para>
	/// <para>
	/// The other way to this outcome is a guard check whose output the worker cut (<see cref="DeviceCommandResultV2.OutputTruncated"/>), which decides nothing in the
	/// orchestration. The applying activity then repeats the guard over the full output inside its own session, and its answer is taken as the guard's. That answer
	/// cannot tell a change that was present before this push from one that an earlier delivery of the same activity applied (a host redelivery after a worker
	/// crash between the apply and its return): in the second case the device holds the change unverified and, with <see cref="ConfigPushSaveMode.Save"/>, unsaved. The
	/// push is deliberately not carried on to verification and save, because verifying on a device whose guard output could not be read whole could roll back
	/// configuration that was there before the push. The result holds the evidence: with <see cref="ConfigChangeV2.BackupBeforeChange"/> and
	/// <see cref="ConfigChangeV2.CaptureAfterChange"/>, equal <see cref="ConfigPushResultV2.BeforeSha256"/> and <see cref="ConfigPushResultV2.AfterSha256"/> mean the
	/// configuration did not change during the push (the change was there before it), while different hashes mean the device changed meanwhile (an earlier delivery, or
	/// anyone else), so read it and save it if it should persist. A skip after a guard step that did decide continues like a success instead (see the push flow).
	/// </para>
	/// </remarks>
	AlreadyApplied = 1,

	/// <summary>The change failed or did not verify, and the rollback commands restored the device (on a commit-model platform: committed the rollback).</summary>
	RolledBack = 2,

	/// <summary>
	/// The push failed. The result says whether the change may have been applied and whether a rollback was attempted.
	/// </summary>
	/// <remarks>
	/// A rejected line ends here (with <see cref="DeviceErrorCodes.CONFIG_REJECTED"/>) unless the rollback restored the device (<see cref="RolledBack"/>).
	/// <see cref="ConfigPushResultV2.ChangeApplied"/> says the complete change is still on the device (a verification that never passed for a change without rollback lines, a rollback that failed, a save that failed).
	/// A failed push whose device may not be in its pre-change state, by either marker, starts its <see cref="ConfigPushResultV2.Error"/> with the advice to read the device before anything is sent to it again.
	/// <see cref="ConfigPushResultV2.PartiallyApplied"/> says whether the device may hold the lines that came before the rejected one: it does not when the rejected line
	/// was the first, and it does not when the worker reports that the device holds none of them (<see cref="DeviceConfigResultV2.RetainedLineCount"/> is <c>0</c>: the
	/// candidate was discarded after the rejection, FortiOS dropped its open block, or the platform keeps its candidate private to the session and discards it when the
	/// session ends: IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux, also after a refused commit), so no rollback was needed.
	/// </remarks>
	Failed = 3,

	/// <summary>
	/// The device did not confirm a commit and, after the orchestration read the device back until its window ended, the change is
	/// proven to be not in effect: the configuration still equals the one read before the change.
	/// </summary>
	/// <remarks>
	/// The device is in its pre-change state and the push can be repeated. This is the ending of a commit that the device did not confirm and that
	/// reading the device back showed was not applied; it is not what a rejected line ends as (that is <see cref="Failed"/>, or <see cref="RolledBack"/> when the rollback
	/// restored the device). On Junos and PAN-OS the lines of such a push may still be pending in the shared candidate configuration, which the running configuration
	/// does not show. It counts as a failure in a fleet push.
	/// </remarks>
	NotApplied = 4,

	/// <summary>
	/// The device did not confirm a commit and reading it back did not show whether the change is in effect. The device needs an
	/// operator's review before anything is sent to it again.
	/// </summary>
	/// <remarks>
	/// The orchestration neither retries nor rolls back in this state. <see cref="ConfigPushResultV2.ErrorCode"/> is
	/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>. It counts as a failure in a fleet push, so a canary device that ends this
	/// way halts the rollout.
	/// </remarks>
	Unknown = 5,
}
