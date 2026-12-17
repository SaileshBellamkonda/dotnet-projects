// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Implements <see cref="NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME"/>: changes one device's configuration safely
/// and returns a <see cref="ConfigPushResultV2"/>, never faulting on a device-level failure.
/// </summary>
/// <remarks>
/// <para>
/// The flow is guard, backup, apply, verify, rollback on failure, save on success. Every branch is decided by
/// <see cref="ConfigPushPolicy"/>, a pure function of the results of the steps that ran; this class runs the step the
/// policy names, classifies the outcome, and feeds it back. Read-only steps (the guard check, the backup, the
/// verification commands) use the retrying client. The applying activity and the save are never retried by the
/// orchestration: a retried apply is made safe by the guard inside the activity's session instead.
/// </para>
/// <para>
/// Verification failures repeat after durable timers (<see cref="BackoffSchedule"/>) until the verification timeout, so
/// a device that needs time to converge is not rolled back early. The change is saved only after it verified.
/// </para>
/// <para>
/// The patterns of a verification (and of a commit read-back) are judged here, on the output the activity returned, which the worker caps
/// (<c>MaxOutputLength</c>, <c>MaxBatchOutputLength</c>). A result whose output was cut (<see cref="DeviceCommandResultV2.OutputTruncated"/>)
/// is never taken for the whole output: neither an absent pattern nor a matching one proves anything (a pattern that ends in <c>$</c> or <c>\b</c> also
/// matches where the text was cut), so the check fails closed (see <see cref="PatternEvaluator.Evaluate"/>) as <see cref="DeviceErrorCodes.UNSUPPORTED"/>
/// (the verification cannot be judged at this limit) rather than as a pass or a mismatch. The guard's check decides nothing on a cut output
/// (see <see cref="PatternEvaluator.EvaluateGuard"/>): the push goes on, and the applying activity repeats the guard over the full output. A skip that the activity then
/// reports ends the push as <see cref="ConfigPushOutcome.AlreadyApplied"/> without a verification or a save (the trade-off is described on
/// <see cref="ConfigPushPolicy"/>).
/// </para>
/// <para>
/// A push with <see cref="ConfigPushSaveMode.Save"/> that commits on IOS-XR, Junos or PAN-OS, which have no save command, is refused by the applying step before its first line (<see cref="DeviceConfigRequestV2.RequireSaveSupport"/>).
/// </para>
/// <para>
/// Platforms with a commit model are supported through <see cref="ConfigChangeV2.CommitAfter"/>: the change is applied and committed by
/// one activity call, and a failed verification is undone by a second call that sends the rollback lines and commits them (the
/// change is already committed by then). A commit that the device does not confirm is never retried or rolled back blindly: the
/// orchestration reads the device back with the retrying read-only clients, on the verification's polling schedule, until
/// <see cref="ConfigChangeV2.CommitReconcileTimeout"/>, and ends as applied, not applied, or unknown (see <see cref="ConfigPushPolicy"/>).
/// </para>
/// <para>
/// What a failed apply left on the device is read in three states (<see cref="NetTillerRollbackOutcome"/>), from the result of the activity or from the reason of its failure, never from the text of a message:
/// <see cref="NetTillerRollbackOutcome.RolledBack"/> ends the push as <see cref="ConfigPushOutcome.RolledBack"/>; <see cref="NetTillerRollbackOutcome.NotNeeded"/> ends it as failed with nothing to undo, unless the
/// line counts of the worker say that lines went out, in which case the more cautious reading wins; <see cref="NetTillerRollbackOutcome.Unknown"/> is a failed and uncertain end, never a success: the push ends as
/// <see cref="ConfigPushOutcome.Failed"/> with <see cref="ConfigPushResultV2.PartiallyApplied"/> set when only part of the change may be on the device or a rollback is unconfirmed, or with
/// <see cref="ConfigPushResultV2.ChangeApplied"/> set when the complete change is still on it (<see cref="ConfigPushOutcome.Unknown"/> is reserved for a commit that the device did not confirm), and in both cases the text of the
/// error starts with a fixed advice to read the device's configuration before anything is sent to it again, so that the advice survives the bound on the text. A failure that carries no code of the activity (the worker
/// was lost) says nothing about the device and is read as unknown. The failure data of the read-only calls (<c>IsRetriable</c> with <c>FailureKind</c>) decides whether a failed verification is checked again. The reads of the push are declared as reads (<see cref="DeviceCommandIntent.ReadOnly"/>), so a failure of one keeps the retriable code of its kind. A guard check or a
/// verification whose read fails because a pattern of the driver or of the prompt ran out of match time (<see cref="DeviceErrorCodes.PATTERN_TIMEOUT"/>) or whose reply came back incomplete (<see cref="DeviceErrorCodes.READ_INCOMPLETE"/>) is made again too, by the orchestration itself (up to
/// <see cref="DeviceRetryPolicyV2.MaxAttempts"/> reads) and by the verification loop: those reads only read, and a failed read is never taken for a pass.
/// </para>
/// </remarks>
/// <seealso cref="ConfigPushInputV2"/>
[Orchestration(Name = NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, Version = NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed partial class ConfigPushOrchestration : OrchestrationBase<ConfigPushInputV2, ConfigPushResultV2>
{
	/// <inheritdoc/>
	protected override async Task<ConfigPushResultV2> ExecuteAsync(EOrchestrationContext context, ConfigPushInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerOrchestrationSupport.Require(OrchestrationInputValidation.ValidateConfigPush(input), nameof(input));

		PushRun run = new(context, input);
		ConfigPushDecision decision = ConfigPushPolicy.Start(run.Plan);

		while (!decision.IsCompleted)
		{
			if (decision.Wait > TimeSpan.Zero)
			{
				await context.CreateTimer(context.CurrentUtcDateTime + decision.Wait, true).ConfigureAwait(true);
			}

			ConfigPushStepResult step = await run.RunStepAsync(decision.Next).ConfigureAwait(true);
			decision = ConfigPushPolicy.Advance(run.Plan, decision, step);
		}

		return await run.BuildResultAsync(decision).ConfigureAwait(true);
	}
}
