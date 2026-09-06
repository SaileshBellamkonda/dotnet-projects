// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// How one target of a <see cref="FleetRunner"/> run ended.
/// </summary>
/// <remarks>
/// Every target of a run gets exactly one outcome. <see cref="Failed"/> and <see cref="TimedOut"/> are the failures that <see cref="FleetOptions.StopOnFirstFailure"/> reacts to; <see cref="Cancelled"/> and
/// <see cref="Skipped"/> are not failures of the target: the caller cancelled the run, or the run stopped before the target was started.
/// </remarks>
public enum FleetOutcome
{
	/// <summary>The operation ran to the end on the target; <see cref="FleetResult{T}.Value"/> holds what it returned. A run that was cancelled after the operation returned, while the call was still ending, reports the target with this outcome and <see cref="FleetResult{T}.CloseCancelled"/>.</summary>
	Succeeded,

	/// <summary>The call failed: the target could not be resolved or reached, or the operation threw. <see cref="FleetResult{T}.Error"/> holds the exception.</summary>
	Failed,

	/// <summary>The target did not finish within <see cref="FleetOptions.PerTargetTimeout"/>. <see cref="FleetResult{T}.Error"/> holds a <see cref="TimeoutException"/>.</summary>
	TimedOut,

	/// <summary>
	/// The run was cancelled before the operation for the target returned, whether the call had been started or not (a call that ended without a value, because it failed or was cancelled, just as the run was cancelled, is reported
	/// the same way). A target with a <see cref="FleetResult{T}.StartedAt"/> may have changed the device: its operation was running, or was cut short by the cancellation. A target without a start time was never started. A target whose
	/// operation had already returned is not reported with this outcome when its call was still ending or had ended well: it is <see cref="Succeeded"/>, with <see cref="FleetResult{T}.CloseCancelled"/> when its call was still ending.
	/// </summary>
	Cancelled,

	/// <summary>The target was not started because an earlier target failed and <see cref="FleetOptions.StopOnFirstFailure"/> was set.</summary>
	Skipped,
}
