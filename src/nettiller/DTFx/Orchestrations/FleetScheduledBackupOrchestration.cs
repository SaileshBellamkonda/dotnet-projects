// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Implements <see cref="NetTillerDTFxConstants.ORCH_FLEET_SCHEDULED_BACKUP_NAME"/>: an eternal loop that backs up a
/// fleet, waits on a durable timer, and repeats.
/// </summary>
/// <remarks>
/// <para>
/// Each execution runs one <see cref="FleetBackupOrchestration"/> child, updates the per-device hashes from its result,
/// waits <see cref="FleetScheduledBackupInputV2.Interval"/>, and continues as new carrying the hashes. That keeps the
/// history of one execution tiny however long the schedule runs, and makes the changed flag of the next backup compare
/// against the latest one. This is the same shape as <c>CleanupOrchestrationV2</c>, without its inline telemetry.
/// </para>
/// <para>
/// A child that faults does not stop the schedule: the iteration simply records no new hashes. Terminate the instance to
/// stop an unbounded schedule. When <see cref="FleetScheduledBackupInputV2.MaxIterations"/> is reached the orchestration
/// completes with the result of the last backup.
/// </para>
/// </remarks>
/// <seealso cref="FleetScheduledBackupInputV2"/>
[Orchestration(Name = NetTillerDTFxConstants.ORCH_FLEET_SCHEDULED_BACKUP_NAME, Version = NetTillerDTFxConstants.ORCH_FLEET_SCHEDULED_BACKUP_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class FleetScheduledBackupOrchestration : OrchestrationBase<FleetScheduledBackupInputV2, FleetResultV2>
{
	/// <inheritdoc/>
	protected override async Task<FleetResultV2> ExecuteAsync(EOrchestrationContext context, FleetScheduledBackupInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerOrchestrationSupport.Require(OrchestrationInputValidation.ValidateScheduledBackup(input), nameof(input));

		FleetResultV2 result;
		try
		{
			result = await context.CreateSubOrchestrationInstance<FleetResultV2>(
				NetTillerDTFxConstants.ORCH_FLEET_BACKUP_NAME,
				NetTillerDTFxConstants.ORCH_FLEET_BACKUP_VERSION,
				context.NewGuid().ToString("N"),
				new FleetBackupInputV2(input.Targets)
				{
					Sources = input.Sources,
					IncludeText = input.IncludeText,
					KeyedHash = input.KeyedHash,
					PreviousHashes = input.PreviousHashes,
					MaxParallel = input.MaxParallel,
					ContinueOnDeviceFailure = input.ContinueOnDeviceFailure,
					MaxFailurePercent = input.MaxFailurePercent,
					Retry = input.Retry,
					ContinueAsNewEvery = input.ContinueAsNewEvery,
				}).ConfigureAwait(true);
		}
		catch (SubOrchestrationFailedException)
		{
			result = new FleetResultV2(new FleetSummaryV2(input.Targets.Count, []) { Aborted = true, AbortReason = "The backup run failed unexpectedly.", NotAttempted = input.Targets.Count });
		}

		Dictionary<string, string> hashes = new(input.PreviousHashes ?? [], StringComparer.OrdinalIgnoreCase);
		foreach (FleetDeviceEntryV2 entry in result.Summary.Devices.Where(static entry => entry.AfterSha256 is not null))
		{
			hashes[entry.Name] = entry.AfterSha256!;
		}

		int iteration = input.Iteration + 1;
		if (input.MaxIterations is { } max && iteration >= max)
		{
			return result;
		}

		await context.CreateTimer(context.CurrentUtcDateTime + input.Interval, true).ConfigureAwait(true);
		context.ContinueAsNew(input with { Iteration = iteration, PreviousHashes = hashes });
		return result;
	}
}
