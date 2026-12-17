// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Represents the input of the <see cref="NetTillerWorkflowConstants.WORKFLOW_FLEET_SCHEDULED_BACKUP_NAME"/> workflow,
/// an eternal loop that backs up a fleet, waits <see cref="Interval"/>, and repeats.
/// </summary>
/// <param name="Targets">
/// The devices, at most <see cref="NetTillerWorkflowConstants.MAX_FLEET_TARGETS"/>, each with a unique
/// <see cref="DeviceTargetV2.Name"/> (compared ignoring case).
/// </param>
/// <remarks>
/// <para>
/// Every iteration runs the <see cref="NetTillerWorkflowConstants.WORKFLOW_FLEET_BACKUP_NAME"/> workflow as a child, waits
/// on a durable timer, and then continues as new with the hashes of the latest backup, so the history of one execution
/// stays tiny however long the schedule runs. Terminate the instance to stop it, or set <see cref="MaxIterations"/>.
/// </para>
/// <para>
/// The first backup starts immediately. A failing iteration does not stop the schedule.
/// </para>
/// </remarks>
public sealed record FleetScheduledBackupInputV2(IReadOnlyList<DeviceTargetV2> Targets) : BaseInput
{
	/// <summary>
	/// Gets or sets the delay between the end of one backup and the start of the next.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to one day.</value>
	public TimeSpan Interval { get; init; } = TimeSpan.FromDays(1);

	/// <summary>
	/// Gets or sets how many backups to run before the workflow completes.
	/// </summary>
	/// <value>A positive count, or <see langword="null"/> (the default) to run until terminated.</value>
	public int? MaxIterations { get; init; }

	/// <summary>
	/// Gets or sets the number of backups already completed. Callers leave it at zero.
	/// </summary>
	/// <value>A count carried through <c>ContinueAsNew</c>.</value>
	public int Iteration { get; init; }

	/// <summary>
	/// Gets or sets which configurations to read on every device.
	/// </summary>
	/// <value>One or more sources. Defaults to <see cref="DeviceConfigSource.Running"/> only.</value>
	public IReadOnlyList<DeviceConfigSource> Sources { get; init; } = [DeviceConfigSource.Running];

	/// <summary>
	/// Gets or sets whether the redacted configuration text of each device is returned in the result of every iteration.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to pass <see cref="FleetBackupInputV2.IncludeText"/> to the fleet backup of each iteration. Defaults to <see langword="false"/>. Above
	/// <see cref="NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS"/> devices the workflow fails before anything is scheduled.
	/// </value>
	public bool IncludeText { get; init; }

	/// <summary>
	/// Gets or sets whether the hash of each device is a keyed hash (HMAC-SHA256) instead of a plain SHA-256.
	/// </summary>
	/// <value><see langword="true"/> to pass <see cref="FleetBackupInputV2.KeyedHash"/> to the fleet backup of each iteration. Defaults to <see langword="false"/>. The key belongs to the worker and never travels in the input.</value>
	public bool KeyedHash { get; init; }

	/// <summary>
	/// Gets or sets the hash of each device's latest backup, by device name. The workflow updates it every iteration.
	/// </summary>
	/// <value>A map from <see cref="DeviceTargetV2.Name"/> to an upper-case hex SHA-256. Empty by default. Names are compared ignoring case, and two that differ only by case are refused (the workflow fails before anything is scheduled).</value>
	public Dictionary<string, string> PreviousHashes { get; init; } = [];

	/// <summary>
	/// Gets or sets the number of devices processed concurrently in each backup.
	/// </summary>
	/// <value>An integer of at least 1. Defaults to <see cref="NetTillerWorkflowConstants.DEFAULT_MAX_PARALLEL"/>.</value>
	public int MaxParallel { get; init; } = NetTillerWorkflowConstants.DEFAULT_MAX_PARALLEL;

	/// <summary>
	/// Gets or sets whether a backup continues after a device fails.
	/// </summary>
	/// <value><see langword="true"/> (the default) to keep going while <see cref="MaxFailurePercent"/> allows.</value>
	public bool ContinueOnDeviceFailure { get; init; } = true;

	/// <summary>
	/// Gets or sets the share of devices, as a percentage of the input list, that may fail before a backup stops.
	/// </summary>
	/// <value>An integer from 0 to 100. Defaults to 100 (never).</value>
	public int MaxFailurePercent { get; init; } = 100;

	/// <summary>
	/// Gets or sets the retry policy for the read steps.
	/// </summary>
	/// <value>A <see cref="DeviceRetryPolicyV2"/>, or <see langword="null"/> for the default policy.</value>
	public DeviceRetryPolicyV2? Retry { get; init; }

	/// <summary>
	/// Gets or sets the number of devices each backup run processes before that run continues as new.
	/// </summary>
	/// <value>An integer of at least 1. Defaults to <see cref="NetTillerWorkflowConstants.DEFAULT_CONTINUE_AS_NEW_EVERY"/>.</value>
	public int ContinueAsNewEvery { get; init; } = NetTillerWorkflowConstants.DEFAULT_CONTINUE_AS_NEW_EVERY;
}
