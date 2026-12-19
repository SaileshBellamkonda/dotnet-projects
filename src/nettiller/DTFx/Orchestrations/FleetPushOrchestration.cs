// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Implements <see cref="NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME"/>: rolls a configuration change across a fleet
/// with canary devices, waves, pauses, and a failure budget.
/// </summary>
/// <remarks>
/// <para>
/// The first <see cref="FleetPushInputV2.CanaryCount"/> devices are changed one at a time; the rollout halts at the
/// first canary that does not end as applied or already applied. The rest follow in waves of
/// <see cref="FleetPushInputV2.WaveSize"/>, with a durable-timer pause before each wave after the first, and the rollout
/// stops once the failed share exceeds <see cref="FleetPushInputV2.MaxFailurePercent"/>. A device counts as failed when
/// its push ends as rolled back, failed, not applied, or unknown (a commit the device did not confirm and the read-back could
/// not settle), so an unknown outcome halts a canary and counts against the budget.
/// </para>
/// <para>
/// Each device runs as a child <see cref="ConfigPushOrchestration"/> with its own history, so the parent keeps one small
/// entry per device (outcome, error code, hashes) and continues as new every
/// <see cref="FleetPushInputV2.ContinueAsNewEvery"/> devices. A child that faults for a non-device reason is recorded as
/// a failed device. Concurrent rollouts that include the same device are not serialized by these orchestrations; a
/// repeated name inside one input is rejected.
/// </para>
/// </remarks>
/// <seealso cref="FleetPushInputV2"/>
[Orchestration(Name = NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME, Version = NetTillerDTFxConstants.ORCH_FLEET_PUSH_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class FleetPushOrchestration : OrchestrationBase<FleetPushInputV2, FleetPushResultV2>
{
	/// <inheritdoc/>
	protected override async Task<FleetPushResultV2> ExecuteAsync(EOrchestrationContext context, FleetPushInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerOrchestrationSupport.Require(OrchestrationInputValidation.ValidateFleetPush(input), nameof(input));

		FleetRunPlan plan = new(
			input.Targets,
			input.Progress,
			input.WaveSize,
			input.CanaryCount,
			input.PauseBetweenWaves,
			new FailureBudget(ContinueOnFailure: true, input.MaxFailurePercent),
			input.ContinueAsNewEvery);

		FleetRunOutcome outcome = await FleetExecutor.RunAsync(
			context,
			plan,
			index => PushDeviceAsync(context, input, input.Targets[index]),
			summary => input with { Progress = summary }).ConfigureAwait(true);

		return new FleetPushResultV2(outcome.Summary, outcome.CanaryHalted);
	}

	private static async Task<FleetDeviceEntryV2> PushDeviceAsync(EOrchestrationContext context, FleetPushInputV2 input, DeviceTargetV2 target)
	{
		try
		{
			ConfigPushResultV2 result = await context.CreateSubOrchestrationInstance<ConfigPushResultV2>(
				NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME,
				NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION,
				context.NewGuid().ToString("N"),
				new ConfigPushInputV2(target, input.Change) { Retry = input.Retry }).ConfigureAwait(true);

			return new FleetDeviceEntryV2(target.Name, result.Outcome.ToString(), result.Outcome is ConfigPushOutcome.RolledBack or ConfigPushOutcome.Failed or ConfigPushOutcome.NotApplied or ConfigPushOutcome.Unknown)
			{
				ErrorCode = result.ErrorCode,
				BeforeSha256 = result.BeforeSha256,
				AfterSha256 = result.AfterSha256,
				Uncertain = result.Outcome == ConfigPushOutcome.Unknown || (result.Outcome == ConfigPushOutcome.Failed && result.PartiallyApplied),
			};
		}
		catch (SubOrchestrationFailedException exception)
		{
			return FleetExecutor.FailedEntry(target.Name, nameof(ConfigPushOutcome.Failed), exception);
		}
	}
}
