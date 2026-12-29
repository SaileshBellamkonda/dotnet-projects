// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>Scans a fleet at an interval. Each round is a fleet scan of its own, which lists the inventory again.</summary>
[Orchestration(Name = ComplianceActivityConstants.ORCH_FLEET_SCHEDULED_SCAN_NAME, Version = ComplianceActivityConstants.ORCH_FLEET_SCHEDULED_SCAN_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The Durable Task engine creates it.")]
internal sealed class ComplianceFleetScheduledScanOrchestration : OrchestrationBase<ComplianceFleetScheduledScanInputV1, ComplianceFleetScanResultV1>
{
	/// <inheritdoc/>
	protected override async Task<ComplianceFleetScanResultV1> ExecuteAsync(EOrchestrationContext context, ComplianceFleetScheduledScanInputV1 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		ComplianceOrchestrationSupport.Require(!string.IsNullOrWhiteSpace(input.Source), "The inventory source is required.");
		ComplianceOrchestrationSupport.RequireFleetShape(input.MaxParallel, input.MaxFailurePercent, input.ContinueAsNewEvery);
		ComplianceOrchestrationSupport.Require(
			input.Interval > TimeSpan.Zero && input.Interval <= TimeSpan.FromDays(NetTillerDTFxConstants.MAX_TIMER_DAYS),
			"The interval must be positive and no longer than a timer can wait.");
		ComplianceOrchestrationSupport.Require(input.MaxIterations is null or >= 1, "The number of rounds must be at least 1.");
		ComplianceOrchestrationSupport.Require(input.Iteration >= 0, "The round must not be negative.");

		ComplianceFleetScanResultV1 result;
		try
		{
			result = await context.CreateSubOrchestrationInstance<ComplianceFleetScanResultV1>(
				ComplianceActivityConstants.ORCH_FLEET_SCAN_NAME,
				ComplianceActivityConstants.ORCH_FLEET_SCAN_VERSION,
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
		catch (SubOrchestrationFailedException)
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
