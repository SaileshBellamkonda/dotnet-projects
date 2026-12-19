// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Planning;

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Implements <see cref="NetTillerWorkflowConstants.WORKFLOW_FLEET_BACKUP_NAME"/>: backs up many devices' configurations as
/// child workflows, in waves, under a failure budget.
/// </summary>
/// <remarks>
/// The fan-out, the failure budget, and the <c>ContinueAsNew</c> carry-over are the same as for
/// <see cref="FleetRunCommandsWorkflow"/>; the child is a <see cref="ConfigBackupWorkflow"/>. Each entry holds
/// the device's hashes and changed flag, never configuration text, so the parent's state stays small.
/// </remarks>
/// <seealso cref="FleetBackupInputV2"/>
[Workflow(Name = NetTillerWorkflowConstants.WORKFLOW_FLEET_BACKUP_NAME, Version = NetTillerWorkflowConstants.WORKFLOW_FLEET_BACKUP_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the workflow engine, so it is not actually unused.")]
internal sealed class FleetBackupWorkflow : WorkflowBase<FleetBackupInputV2, FleetResultV2>
{
	/// <inheritdoc/>
	protected override async Task<FleetResultV2> ExecuteAsync(WorkflowRunContext context, FleetBackupInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerWorkflowSupport.Require(WorkflowInputValidation.ValidateFleetBackup(input), nameof(input));

		Dictionary<string, string> previous = new(input.PreviousHashes ?? [], StringComparer.OrdinalIgnoreCase);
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
			index => BackUpDeviceAsync(context, input, previous, input.Targets[index]),
			summary => input with { Progress = summary }).ConfigureAwait(true);

		return new FleetResultV2(outcome.Summary);
	}

	private static async Task<FleetDeviceEntryV2> BackUpDeviceAsync(WorkflowRunContext context, FleetBackupInputV2 input, Dictionary<string, string> previous, DeviceTargetV2 target)
	{
		try
		{
			ConfigBackupResultV2 result = await context.CreateSubWorkflow<ConfigBackupResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_NAME,
				NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_VERSION,
				context.NewGuid().ToString("N"),
				new ConfigBackupInputV2(target)
				{
					Sources = input.Sources,
					PreviousSha256 = previous.GetValueOrDefault(target.Name),
					IncludeText = input.IncludeText,
					KeyedHash = input.KeyedHash,
					Retry = input.Retry,
				}).ConfigureAwait(true);

			return new FleetDeviceEntryV2(target.Name, result.Outcome.ToString(), result.Outcome != DeviceOutcome.Succeeded)
			{
				ErrorCode = result.ErrorCode,
				BeforeSha256 = result.PreviousSha256,
				AfterSha256 = result.Sha256,
				Changed = result.Outcome == DeviceOutcome.Succeeded ? result.Changed : null,
				Text = input.IncludeText && result.Outcome == DeviceOutcome.Succeeded ? result.Snapshots[0].Text : null,
				KeyedHash = result.KeyedHash,
			};
		}
		catch (SubWorkflowFailedException exception)
		{
			return FleetExecutor.FailedEntry(target.Name, nameof(DeviceOutcome.Failed), exception);
		}
	}
}
