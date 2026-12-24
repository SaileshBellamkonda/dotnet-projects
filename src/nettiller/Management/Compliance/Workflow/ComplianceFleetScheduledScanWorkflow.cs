// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// Runs a fleet scan, waits for the interval and starts over with a new history, until the last round is done.
/// </summary>
/// <remarks>
/// Each round is a child workflow that lists the inventory again. A round that fails, for example because the
/// inventory could not be listed, is reported as aborted and the schedule goes on.
/// </remarks>
[Workflow(Name = ComplianceWorkflowConstants.WORKFLOW_FLEET_SCHEDULED_SCAN_NAME, Version = ComplianceWorkflowConstants.WORKFLOW_FLEET_SCHEDULED_SCAN_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
internal sealed class ComplianceFleetScheduledScanWorkflow : WorkflowBase<ComplianceFleetScheduledScanInputV1, ComplianceFleetScanResultV1>
{
	/// <inheritdoc/>
	protected override async Task<ComplianceFleetScanResultV1> ExecuteAsync(WorkflowRunContext context, ComplianceFleetScheduledScanInputV1 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		ComplianceWorkflowSupport.Require(!string.IsNullOrWhiteSpace(input.Source), "The inventory source is required.");
		ComplianceWorkflowSupport.RequireFleetShape(input.MaxParallel, input.MaxFailurePercent, input.ContinueAsNewEvery);
		ComplianceWorkflowSupport.Require(
			input.Interval > TimeSpan.Zero && input.Interval <= TimeSpan.FromDays(NetTillerWorkflowConstants.MAX_TIMER_DAYS),
			"The interval must be positive and no longer than a timer can wait.");
		ComplianceWorkflowSupport.Require(input.MaxIterations is null or >= 1, "The number of rounds must be at least 1.");
		ComplianceWorkflowSupport.Require(input.Iteration >= 0, "The round must not be negative.");

		ComplianceFleetScanResultV1 result;
		try
		{
			result = await context.CreateSubWorkflow<ComplianceFleetScanResultV1>(
				ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_NAME,
				ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_VERSION,
				context.NewGuid().ToString("N"),
				new ComplianceFleetScanInputV1(input.Source)
				{
					ListingDomain = input.ListingDomain,
					Sites = input.Sites,
					Roles = input.Roles,
					Tags = input.Tags,
					ConfigSource = input.ConfigSource,
					RulePackId = input.RulePackId,
					DriftMode = input.DriftMode,
					IncludeEvidence = input.IncludeEvidence,
					Retry = input.Retry,
					MaxParallel = input.MaxParallel,
					ContinueOnDeviceFailure = input.ContinueOnDeviceFailure,
					MaxFailurePercent = input.MaxFailurePercent,
					ContinueAsNewEvery = input.ContinueAsNewEvery,
				}).ConfigureAwait(true);
		}
		catch (SubWorkflowFailedException)
		{
			result = new ComplianceFleetScanResultV1(new ComplianceFleetScanSummaryV1(0, []) { Aborted = true, AbortReason = "The scan round failed." });
		}

		int iteration = input.Iteration + 1;
		if (input.MaxIterations is { } rounds && iteration >= rounds)
		{
			return result;
		}

		_ = await context.CreateTimer(context.CurrentUtcDateTime + input.Interval, true).ConfigureAwait(true);
		context.ContinueAsNew(input with { Iteration = iteration });
		return result;
	}
}
