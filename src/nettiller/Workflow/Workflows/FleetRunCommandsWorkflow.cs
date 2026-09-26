// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Planning;

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Implements <see cref="NetTillerWorkflowConstants.WORKFLOW_FLEET_RUN_NAME"/>: runs commands on many devices as child
/// workflows, in waves, under a failure budget.
/// </summary>
/// <remarks>
/// <para>
/// Each device runs in a child <see cref="DeviceRunCommandsWorkflow"/> with its own history. The parent keeps one
/// small <see cref="FleetDeviceEntryV2"/> per device and continues as new every
/// <see cref="FleetRunInputV2.ContinueAsNewEvery"/> devices, so its history stays bounded. Child instance ids come from
/// <c>NewGuid</c> of the workflow context: unique and identical on replay (deterministic ids that repeat would fail
/// on the backend).
/// </para>
/// <para>
/// A child that faults for a reason other than a device failure is recorded as a failed device, so one bad child never
/// faults the fleet.
/// </para>
/// </remarks>
/// <seealso cref="FleetRunInputV2"/>
[Workflow(Name = NetTillerWorkflowConstants.WORKFLOW_FLEET_RUN_NAME, Version = NetTillerWorkflowConstants.WORKFLOW_FLEET_RUN_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the workflow engine, so it is not actually unused.")]
internal sealed class FleetRunCommandsWorkflow : WorkflowBase<FleetRunInputV2, FleetResultV2>
{
	/// <inheritdoc/>
	protected override async Task<FleetResultV2> ExecuteAsync(WorkflowRunContext context, FleetRunInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerWorkflowSupport.Require(WorkflowInputValidation.ValidateFleetRun(input), nameof(input));

		CommandRunSpecV2 spec = input.IncludeOutputs
			? input.Spec
			: input.Spec with { Options = input.Spec.Options | DeviceCommandOptions.SkipOutput };
		FleetRunPlan plan = new(
			input.Targets,
			input.Progress,
			input.MaxParallel,
			CanaryCount: 0,
			Pause: TimeSpan.Zero,
			new FailureBudget(input.ContinueOnDeviceFailure, input.MaxFailurePercent),
			input.ContinueAsNewEvery);

		FleetRunOutcome outcome = await FleetExecutor.RunAsync(
			context,
			plan,
			index => RunDeviceAsync(context, input, spec, input.Targets[index]),
			summary => input with { Progress = summary }).ConfigureAwait(true);

		return new FleetResultV2(outcome.Summary);
	}

	private static async Task<FleetDeviceEntryV2> RunDeviceAsync(WorkflowRunContext context, FleetRunInputV2 input, CommandRunSpecV2 spec, DeviceTargetV2 target)
	{
		try
		{
			DeviceRunResultV2 result = await context.CreateSubWorkflow<DeviceRunResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_NAME,
				NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_VERSION,
				context.NewGuid().ToString("N"),
				new DeviceRunInputV2(target, spec) { Retry = input.Retry }).ConfigureAwait(true);

			return new FleetDeviceEntryV2(target.Name, result.Outcome.ToString(), result.Outcome != DeviceOutcome.Succeeded)
			{
				ErrorCode = result.ErrorCode,
				Commands = input.IncludeOutputs ? result.Commands : null,
			};
		}
		catch (SubWorkflowFailedException exception)
		{
			return FleetExecutor.FailedEntry(target.Name, nameof(DeviceOutcome.Failed), exception);
		}
	}
}
