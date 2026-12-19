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
/// fleet result carries hashes and a changed flag per device, and the redacted configuration text only when <see cref="IncludeText"/> is set. The text of every device
/// is part of the progress that each <c>ContinueAsNew</c> carries, so a backup that asks for it accepts at most <see cref="NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS"/> devices.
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
	/// Gets or sets whether the redacted configuration text of each device is returned in its entry.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to return the text of the first requested source in <see cref="FleetDeviceEntryV2.Text"/>. Defaults to <see langword="false"/>. Above
	/// <see cref="NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS"/> devices the workflow fails before anything is scheduled.
	/// </value>
	/// <remarks>
	/// A configuration can be as large as the worker's configuration limit, and the entries travel through every <c>ContinueAsNew</c> and are stored in the history of the workflow,
	/// so the size of the history grows with the text of every device. Keep the list short, or take the hashes and read the text of a device that changed.
	/// </remarks>
	public bool IncludeText { get; init; }

	/// <summary>
	/// Gets or sets whether the hash of each device is a keyed hash (HMAC-SHA256) instead of a plain SHA-256.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to ask every device's backup for keyed hashes (see <see cref="ConfigBackupInputV2.KeyedHash"/>). Defaults to <see langword="false"/>. The key belongs to the worker and never
	/// travels in the input. A device whose worker holds no key fails with <see cref="DeviceErrorCodes.UNSUPPORTED"/> before the device is contacted. <see cref="PreviousHashes"/> must be keyed hashes of the same key,
	/// or every device reads as changed.
	/// </value>
	public bool KeyedHash { get; init; }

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
