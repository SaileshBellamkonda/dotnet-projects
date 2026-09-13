// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Decides the steps of a safe configuration push as a pure function of the results of the steps that ran.
/// </summary>
/// <remarks>
/// <para>
/// The normal path is guard, backup, apply, verify, save. A failed or unverified change is rolled back when rollback
/// commands exist. The orchestration runs the step named by a decision, classifies what happened as a
/// <see cref="ConfigPushStepResult"/>, and asks <see cref="Advance"/> for the next decision, so all branching lives here
/// where it can be tested exhaustively without a device or a durable engine.
/// </para>
/// <para>
/// The transitions are:
/// </para>
/// <list type="bullet">
///   <item>Guard: a skip match ends as AlreadyApplied; a failed precondition ends as Failed with <c>VerifyFailed</c> and
///   no rollback (nothing was changed); a fault ends as Failed; otherwise continue to Backup or Apply.</item>
///   <item>Backup: a fault ends as Failed, because a change is never applied without the backup that was asked for.</item>
///   <item>Apply: the applying session reports what it left on the device in three states (<see cref="NetTillerRollbackOutcome"/>). A rollback that is in effect ends the push as RolledBack, for a rejected line
///   (<c>ConfigRejected</c>) and for any other fault (its own code) alike. Otherwise a fault ends as Failed (with the rollback the activity ran in its own session reported in
///   <see cref="ConfigPushDecision.RollbackAttempted"/>, and flagged as partially applied when the failure says that the device may hold part of the
///   change: lines were accepted and no rollback is confirmed, or the rollback outcome is unknown); a rejected line ends as Failed with <c>ConfigRejected</c>, flagged as partially applied when the
///   outcome is unknown or earlier lines were sent and the worker does not report that the device holds none of them (never as applied); nothing accepted (<see cref="NetTillerRollbackOutcome.NotNeeded"/>) is
///   never flagged; a guard skip inside the session means an earlier attempt of the same activity already applied the
///   change (or that it landed after the guard step), so it continues like a success, unless the guard step could not decide because its
///   output was cut, when the session's answer is taken as the guard's and the push ends as AlreadyApplied (see below).</item>
///   <item>Verify: success continues to Save (or ends as Applied); a mismatch or a retriable fault waits and re-checks
///   until the verification timeout; a non-retriable fault stops re-checking at once. When time is up the change is rolled
///   back if rollback commands exist, otherwise the push ends as Failed with the verification's code and the change still applied (<see cref="ConfigPushDecision.ChangeApplied"/>).</item>
///   <item>Rollback: success ends as RolledBack with the reason code; a failed rollback ends as Failed with the reason
///   code and the change still applied.</item>
///   <item>Save: success ends as Applied; a fault ends as Failed with the change still applied and not saved, except that an
///   unsupported save ends as Applied (flagged) when the plan accepts a device type without a save command.</item>
/// </list>
/// <para>
/// A skip that the applying session reports after an undecided guard step ends the push as <see cref="ConfigPushOutcome.AlreadyApplied"/> without a verification or a
/// save. The alternative, to continue like a success, would verify, and roll back on a mismatch, a device whose guard output could not be read whole, where the
/// skip may only mean that the change was there before the push, and the rollback lines would remove configuration this push never added. The price is that this
/// ending cannot tell a change that was present before the push from one that an earlier delivery of the same activity applied (a redelivery after a worker
/// crash between the apply and its return), which leaves the device changed, unverified, and (with <see cref="ConfigPushSaveMode.Save"/>) unsaved. The push
/// result carries the evidence, the hash read before the change and the one read after it (see <see cref="ConfigPushOutcome.AlreadyApplied"/>). A redelivered
/// activity sends no line twice when the change has a guard whose skip pattern matches the state after the change, because the guard runs in the activity's session
/// before its first line is written; a change without such a guard sends its lines again.
/// </para>
/// <para>
/// A commit that the device did not confirm (<see cref="ConfigPushStepKind.CommitUnknown"/>) is never retried and never rolled back
/// blindly. The planner asks for a read-back of the device instead, which repeats after waits until the reconcile timeout:
/// </para>
/// <list type="bullet">
///   <item>After the apply: the post-change state (a verification pass) ends the read-back at once and the push continues to Save
///   or ends as Applied; a configuration equal to the one before the change is only trusted when the window ends, then the push ends
///   as NotApplied (an earlier read can be a commit that has not finished); any other result ends as Unknown when the window ends.
///   A configuration that differs from the one before the change cannot be proven to be the change without a verification, so it
///   ends as Unknown at once. A configuration equal to the one before the change wins over a verification that passes, because such a
///   verification does not tell the two states apart. Without both a backup hash and a verification there is no evidence to read
///   back, and the push ends as Unknown without reading.</item>
///   <item>After the rollback: the configuration equal to the one before the change ends as RolledBack at once; anything else
///   ends as Unknown when the window ends, and without a backup hash at once.</item>
/// </list>
/// </remarks>
internal static class ConfigPushPolicy
{
	/// <summary>
	/// Gets the first step of a push.
	/// </summary>
	/// <param name="plan">The plan of the push.</param>
	/// <returns>A decision to run the first step.</returns>
	public static ConfigPushDecision Start(ConfigPushPlan plan) => plan.HasGuard
		? new ConfigPushDecision(ConfigPushPhase.Guard)
		: AfterGuard(plan);

	/// <summary>
	/// Gets the step that follows a step that just ran.
	/// </summary>
	/// <param name="plan">The plan of the push.</param>
	/// <param name="current">The decision the orchestration just acted on; its <see cref="ConfigPushDecision.Next"/> is the step that ran.</param>
	/// <param name="result">What happened when the step ran.</param>
	/// <returns>The next decision.</returns>
	/// <exception cref="InvalidOperationException"><paramref name="current"/> is already completed.</exception>
	public static ConfigPushDecision Advance(ConfigPushPlan plan, ConfigPushDecision current, ConfigPushStepResult result)
	{
		return current.Next switch
		{
			ConfigPushPhase.Guard => AfterGuardStep(plan, current, result),
			ConfigPushPhase.Backup => result.Kind == ConfigPushStepKind.Faulted
				? Fail(current, result.ErrorCode)
				: new ConfigPushDecision(ConfigPushPhase.Apply),
			ConfigPushPhase.Apply => AfterApplyStep(plan, current, result),
			ConfigPushPhase.Verify => AfterVerifyStep(plan, current, result),
			ConfigPushPhase.Rollback => AfterRollbackStep(plan, current, result),
			ConfigPushPhase.Save => AfterSaveStep(plan, current, result),
			ConfigPushPhase.ReconcileApply => AfterReconcileApplyStep(plan, current, result),
			ConfigPushPhase.ReconcileRollback => AfterReconcileRollbackStep(plan, current, result),
			_ => throw new InvalidOperationException("The push is already completed."),
		};
	}

	private static ConfigPushDecision AfterGuard(ConfigPushPlan plan) => plan.BackupBeforeChange
		? new ConfigPushDecision(ConfigPushPhase.Backup)
		: new ConfigPushDecision(ConfigPushPhase.Apply);

	private static ConfigPushDecision AfterGuardStep(ConfigPushPlan plan, ConfigPushDecision current, ConfigPushStepResult result) => result.Kind switch
	{
		ConfigPushStepKind.Faulted => Fail(current, result.ErrorCode),
		ConfigPushStepKind.GuardSkip => Complete(ConfigPushOutcome.AlreadyApplied, null, changeApplied: false, rollbackAttempted: false),
		ConfigPushStepKind.GuardRejected => Fail(current, DeviceErrorCodes.VERIFY_FAILED),
		_ => AfterGuard(plan),
	};

	private static ConfigPushDecision AfterApplyStep(ConfigPushPlan plan, ConfigPushDecision current, ConfigPushStepResult result)
	{
		switch (result.Kind)
		{
			case ConfigPushStepKind.Faulted:
				// The activity may have rolled back in its own session before it raised, and may have left part of the change behind; the failure says so, in three states. A rollback that is in effect
				// restores the device, exactly as it does for a rejected line; a failure that leaves the device in an unknown state is flagged as partially applied.
				return result.IsRolledBack
					? Complete(ConfigPushOutcome.RolledBack, result.ErrorCode ?? DeviceErrorCodes.UNKNOWN, changeApplied: false, rollbackAttempted: true)
					: Complete(ConfigPushOutcome.Failed, result.ErrorCode ?? DeviceErrorCodes.UNKNOWN, current.ChangeApplied, current.RollbackAttempted || result.RollbackAttempted, partiallyApplied: result.PartiallyApplied || result.Rollback == NetTillerRollbackOutcome.Unknown);
			case ConfigPushStepKind.CommitUnknown:
				return plan.BackupBeforeChange || plan.HasVerify
					? new ConfigPushDecision(ConfigPushPhase.ReconcileApply, ErrorCode: DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, Wait: FirstReconcileWait(plan), RollbackAttempted: current.RollbackAttempted)
					: Unknown(current.RollbackAttempted);
			case ConfigPushStepKind.GuardSkipAfterUndecidedGuard:
				// The guard step could not read its whole output, so the applying session's answer is taken as the guard's, as if the guard step had said so. It cannot tell a change
				// that was there before this push from one that an earlier delivery of the activity applied; verifying here could roll back configuration this push never added.
				return Complete(ConfigPushOutcome.AlreadyApplied, null, changeApplied: false, rollbackAttempted: false);
			case ConfigPushStepKind.ApplyRejected:
				return result.IsRolledBack
					? Complete(ConfigPushOutcome.RolledBack, DeviceErrorCodes.CONFIG_REJECTED, changeApplied: false, rollbackAttempted: true)
					: Complete(ConfigPushOutcome.Failed, DeviceErrorCodes.CONFIG_REJECTED, changeApplied: false, rollbackAttempted: result.RollbackAttempted, partiallyApplied: result.Rollback == NetTillerRollbackOutcome.Unknown || EarlierLinesMayBeOnTheDevice(result));
			default:
				ConfigPushDecision applied = current with { ChangeApplied = true };
				return plan.HasVerify
					? applied with { Next = ConfigPushPhase.Verify }
					: AfterVerified(plan, applied);
		}
	}

	private static ConfigPushDecision AfterVerifyStep(ConfigPushPlan plan, ConfigPushDecision current, ConfigPushStepResult result)
	{
		if (result.Kind == ConfigPushStepKind.Succeeded)
		{
			return AfterVerified(plan, current);
		}

		string reason = result.Kind == ConfigPushStepKind.Faulted
			? result.ErrorCode ?? DeviceErrorCodes.UNKNOWN
			: DeviceErrorCodes.VERIFY_FAILED;

		bool worthWaiting = result.Kind != ConfigPushStepKind.Faulted || result.CanBeRepeated;
		if (worthWaiting && plan.VerifySchedule is { } schedule && schedule.NextDelay(result.Attempt, result.Elapsed, plan.VerifyTimeout) is { } wait)
		{
			return current with { Wait = wait, ErrorCode = reason };
		}

		return plan.HasRollback
			? new ConfigPushDecision(ConfigPushPhase.Rollback, ErrorCode: reason, ChangeApplied: current.ChangeApplied, RollbackAttempted: true)
			: Complete(ConfigPushOutcome.Failed, reason, current.ChangeApplied, current.RollbackAttempted);
	}

	private static ConfigPushDecision AfterVerified(ConfigPushPlan plan, ConfigPushDecision current) => plan.SaveAfterVerify
		? current with { Next = ConfigPushPhase.Save, Wait = TimeSpan.Zero, ErrorCode = null }
		: Complete(ConfigPushOutcome.Applied, null, current.ChangeApplied, current.RollbackAttempted);

	private static ConfigPushDecision AfterRollbackStep(ConfigPushPlan plan, ConfigPushDecision current, ConfigPushStepResult result)
	{
		switch (result.Kind)
		{
			case ConfigPushStepKind.Succeeded:
				return Complete(ConfigPushOutcome.RolledBack, current.ErrorCode, changeApplied: false, rollbackAttempted: true);
			case ConfigPushStepKind.CommitUnknown:
				// Only the hash read before the change can prove that the rollback took effect.
				return plan.BackupBeforeChange
					? new ConfigPushDecision(ConfigPushPhase.ReconcileRollback, ErrorCode: current.ErrorCode, Wait: FirstReconcileWait(plan), ChangeApplied: true, RollbackAttempted: true)
					: Unknown(rollbackAttempted: true);
			default:
				return Complete(ConfigPushOutcome.Failed, current.ErrorCode, changeApplied: true, rollbackAttempted: true);
		}
	}

	private static ConfigPushDecision AfterSaveStep(ConfigPushPlan plan, ConfigPushDecision current, ConfigPushStepResult result)
	{
		if (result.Kind == ConfigPushStepKind.Succeeded)
		{
			return Complete(ConfigPushOutcome.Applied, null, current.ChangeApplied, current.RollbackAttempted);
		}

		// A device type without a save command (a commit is what persists there) is accepted only when the plan says so; the flag keeps the report honest.
		return plan.SaveIfSupported && result.Kind == ConfigPushStepKind.Faulted && result.ErrorCode == DeviceErrorCodes.UNSUPPORTED
			? Complete(ConfigPushOutcome.Applied, null, current.ChangeApplied, current.RollbackAttempted, saveUnsupported: true)
			: Fail(current, result.ErrorCode);
	}

	private static ConfigPushDecision AfterReconcileApplyStep(ConfigPushPlan plan, ConfigPushDecision current, ConfigPushStepResult result)
	{
		switch (result.Kind)
		{
			case ConfigPushStepKind.StateApplied:
				return AfterVerified(plan, current with { ChangeApplied = true, Wait = TimeSpan.Zero, ErrorCode = null });
			case ConfigPushStepKind.StateUnproven when !plan.HasVerify:
				// The configuration differs from the one before the change and there is nothing to tell whether it is the change.
				return Unknown(current.RollbackAttempted);
			default:
				// StateUnchanged is trusted only when the window ends (the commit may still be running); every other result is inconclusive.
				return NextReconcileWait(plan, result) is { } wait
					? current with { Wait = wait }
					: result.Kind == ConfigPushStepKind.StateUnchanged
						? Complete(ConfigPushOutcome.NotApplied, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, current.RollbackAttempted)
						: Unknown(current.RollbackAttempted);
		}
	}

	private static ConfigPushDecision AfterReconcileRollbackStep(ConfigPushPlan plan, ConfigPushDecision current, ConfigPushStepResult result)
	{
		if (result.Kind == ConfigPushStepKind.StateUnchanged)
		{
			return Complete(ConfigPushOutcome.RolledBack, current.ErrorCode, changeApplied: false, rollbackAttempted: true);
		}

		return NextReconcileWait(plan, result) is { } wait
			? current with { Wait = wait }
			: Unknown(rollbackAttempted: true);
	}

	private static TimeSpan FirstReconcileWait(ConfigPushPlan plan)
		=> plan.ReconcileSchedule?.NextDelay(0, TimeSpan.Zero, plan.ReconcileTimeout) ?? TimeSpan.Zero;

	private static TimeSpan? NextReconcileWait(ConfigPushPlan plan, ConfigPushStepResult result)
		=> plan.ReconcileSchedule?.NextDelay(result.Attempt, result.Elapsed, plan.ReconcileTimeout);

	private static ConfigPushDecision Unknown(bool rollbackAttempted)
		=> Complete(ConfigPushOutcome.Unknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted);

	private static ConfigPushDecision Fail(ConfigPushDecision current, string? errorCode)
		=> Complete(ConfigPushOutcome.Failed, errorCode ?? DeviceErrorCodes.UNKNOWN, current.ChangeApplied, current.RollbackAttempted);

	// The worker's three-state rollback outcome is the first answer (Unknown: the device may hold part of the change); this reading of the line counts is the second, and the more cautious of the two wins,
	// so a result that reports NotNeeded can never clear what the counts say. A worker that reports what the device still holds after the rejection (RetainedLineCount: a discarded candidate, a FortiOS block
	// that was aborted, a private candidate that is discarded when the session leaves configuration mode: IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux) is believed: zero means that none of the earlier lines is
	// there, whatever LinesSent says (a refused commit of the only line reads as LinesSent 0, which alone would be "unknown"). Otherwise a rejected line is counted in LinesSent, so exactly one means that the
	// device received nothing before it, and zero is "not reported": the safe reading of that is that earlier lines may be there.
	private static bool EarlierLinesMayBeOnTheDevice(ConfigPushStepResult result) => result.RetainedLineCount is { } retained ? retained > 0 : result.LinesSent != 1;

	private static ConfigPushDecision Complete(ConfigPushOutcome outcome, string? errorCode, bool changeApplied, bool rollbackAttempted, bool saveUnsupported = false, bool partiallyApplied = false)
		=> new(ConfigPushPhase.Completed, outcome, errorCode, TimeSpan.Zero, changeApplied, rollbackAttempted, saveUnsupported, partiallyApplied);
}
