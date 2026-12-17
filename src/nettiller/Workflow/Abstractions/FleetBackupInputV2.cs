// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Represents the input of the <see cref="NetTillerWorkflowConstants.WORKFLOW_FLEET_BACKUP_NAME"/> workflow, which backs
/// up many devices' configurations in waves.
/// </summary>
/// <param name="Targets">
/// The devices, at most <see cref="NetTillerWorkflowConstants.MAX_FLEET_TARGETS"/>, each with a unique
/// <see cref="DeviceTargetV2.Name"/> (compared ignoring case).
/// </param>
/// <remarks>
/// Each device runs in its own child workflow (<see cref="NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_NAME"/>). The
/// fleet result carries hashes and a changed flag per device, never configuration text.
/// </remarks>
public sealed record FleetBackupInputV2(IReadOnlyList<DeviceTargetV2> Targets) : BaseInput
{
	/// <summary>
	/// Gets or sets which configurations to read on every device.
	/// </summary>
	/// <value>One or more sources. Defaults to <see cref="DeviceConfigSource.Running"/> only.</value>
	public IReadOnlyList<DeviceConfigSource> Sources { get; init; } = [DeviceConfigSource.Running];

	/// <summary>
	/// Gets or sets the hash of each device's previous backup, by device name (compared ignoring case).
	/// </summary>
	/// <value>A map from <see cref="DeviceTargetV2.Name"/> to an upper-case hex SHA-256. Empty by default. Two names that differ only by case are refused (the workflow fails before anything is scheduled): each device may appear once.</value>
	public Dictionary<string, string> PreviousHashes { get; init; } = [];

	/// <summary>
	/// Gets or sets the number of devices processed concurrently.
	/// </summary>
	/// <value>An integer of at least 1. Defaults to <see cref="NetTillerWorkflowConstants.DEFAULT_MAX_PARALLEL"/>.</value>
	public int MaxParallel { get; init; } = NetTillerWorkflowConstants.DEFAULT_MAX_PARALLEL;

	/// <summary>
	/// Gets or sets whether the run continues after a device fails.
	/// </summary>
	/// <value><see langword="true"/> (the default) to keep going while <see cref="MaxFailurePercent"/> allows.</value>
	public bool ContinueOnDeviceFailure { get; init; } = true;

	/// <summary>
	/// Gets or sets the share of devices, as a percentage of the input list, that may fail before the run stops.
	/// </summary>
	/// <value>An integer from 0 to 100. Defaults to 100 (never).</value>
	public int MaxFailurePercent { get; init; } = 100;

	/// <summary>
	/// Gets or sets the retry policy for the read steps.
	/// </summary>
	/// <value>A <see cref="DeviceRetryPolicyV2"/>, or <see langword="null"/> for the default policy.</value>
	public DeviceRetryPolicyV2? Retry { get; init; }

	/// <summary>
	/// Gets or sets the number of devices processed before the workflow continues as new.
	/// </summary>
	/// <value>An integer of at least 1. Defaults to <see cref="NetTillerWorkflowConstants.DEFAULT_CONTINUE_AS_NEW_EVERY"/>.</value>
	public int ContinueAsNewEvery { get; init; } = NetTillerWorkflowConstants.DEFAULT_CONTINUE_AS_NEW_EVERY;

	/// <summary>
	/// Gets or sets the progress carried over from a previous execution. Callers leave it <see langword="null"/>.
	/// </summary>
	/// <value>The summary of the devices already processed, or <see langword="null"/> on the first execution.</value>
	public FleetSummaryV2? Progress { get; init; }
}
