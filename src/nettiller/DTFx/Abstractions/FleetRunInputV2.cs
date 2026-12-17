// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the input of the <see cref="NetTillerDTFxConstants.ORCH_FLEET_RUN_NAME"/> orchestration, which runs
/// commands on many devices in waves.
/// </summary>
/// <param name="Targets">
/// The devices, at most <see cref="NetTillerDTFxConstants.MAX_FLEET_TARGETS"/>, each with a unique
/// <see cref="DeviceTargetV2.Name"/> (compared ignoring case).
/// </param>
/// <param name="Spec">The commands and how to execute them.</param>
/// <remarks>
/// <para>
/// Each device runs in its own child orchestration (<see cref="NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME"/>), so the
/// parent keeps only one small entry per device. Devices run in waves of <see cref="MaxParallel"/>; after a wave the
/// failure budget decides whether to continue.
/// </para>
/// <para>
/// An input that breaks a limit (too many targets, a duplicate name, a non-positive wave size) fails the orchestration
/// before anything is scheduled.
/// </para>
/// </remarks>
public sealed record FleetRunInputV2(IReadOnlyList<DeviceTargetV2> Targets, CommandRunSpecV2 Spec) : BaseInput
{
	/// <summary>
	/// Gets or sets the number of devices processed concurrently.
	/// </summary>
	/// <value>An integer of at least 1. Defaults to <see cref="NetTillerDTFxConstants.DEFAULT_MAX_PARALLEL"/>.</value>
	public int MaxParallel { get; init; } = NetTillerDTFxConstants.DEFAULT_MAX_PARALLEL;

	/// <summary>
	/// Gets or sets whether the run continues after a device fails.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to keep going while <see cref="MaxFailurePercent"/> allows; <see langword="false"/> to stop
	/// after the first wave that contains a failure. Defaults to <see langword="true"/>.
	/// </value>
	public bool ContinueOnDeviceFailure { get; init; } = true;

	/// <summary>
	/// Gets or sets the share of devices, as a percentage of the input list, that may fail before the run stops.
	/// </summary>
	/// <value>An integer from 0 to 100. The run stops once the failed share is strictly greater. Defaults to 100 (never).</value>
	public int MaxFailurePercent { get; init; } = 100;

	/// <summary>
	/// Gets or sets whether each device's command outputs are kept in the fleet result.
	/// </summary>
	/// <value>
	/// <see langword="false"/> (the default) forces <see cref="DeviceCommandOptions.SkipOutput"/> so the result only holds
	/// statuses. <see langword="true"/> keeps outputs, which grow the orchestration history; use it for small fleets.
	/// </value>
	public bool IncludeOutputs { get; init; }

	/// <summary>
	/// Gets or sets the retry policy for the per-device batch activity.
	/// </summary>
	/// <value>A <see cref="DeviceRetryPolicyV2"/>, or <see langword="null"/> for the default policy.</value>
	public DeviceRetryPolicyV2? Retry { get; init; }

	/// <summary>
	/// Gets or sets the number of devices processed before the orchestration continues as new.
	/// </summary>
	/// <value>An integer of at least 1. Defaults to <see cref="NetTillerDTFxConstants.DEFAULT_CONTINUE_AS_NEW_EVERY"/>.</value>
	public int ContinueAsNewEvery { get; init; } = NetTillerDTFxConstants.DEFAULT_CONTINUE_AS_NEW_EVERY;

	/// <summary>
	/// Gets or sets the progress carried over from a previous execution. Callers leave it <see langword="null"/>.
	/// </summary>
	/// <value>The summary of the devices already processed, or <see langword="null"/> on the first execution.</value>
	public FleetSummaryV2? Progress { get; init; }
}
