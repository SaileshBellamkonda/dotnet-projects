// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Represents the result of the <see cref="NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_NAME"/> workflow.
/// </summary>
/// <param name="DeviceName">The <see cref="DeviceTargetV2.Name"/> of the device.</param>
/// <param name="Outcome">Whether every requested source was read.</param>
/// <remarks>
/// <para>
/// The output of the configuration backup workflow, and the per-device result that the fleet backup collects. A device-level failure is reported through
/// <see cref="DeviceOutcome.Failed"/> with <see cref="ErrorCode"/> and <see cref="Error"/> instead of faulting the workflow; <see cref="Error"/> never contains
/// device output.
/// </para>
/// <para>
/// On success, <see cref="Sha256"/> is the hash of the first requested source and is the value to keep as the <c>PreviousSha256</c> of the next run, and
/// <see cref="Changed"/> compares it with <see cref="PreviousSha256"/> (it is <see langword="true"/> when there was no previous hash). <see cref="Snapshots"/> holds one
/// entry per source that was read. The redacted text is included only when the input asked for it (<see cref="ConfigBackupInputV2.IncludeText"/>), because the the workflow engine
/// history is not a secrets store.
/// </para>
/// </remarks>
public sealed record ConfigBackupResultV2(string DeviceName, DeviceOutcome Outcome) : BaseResult
{
	/// <summary>
	/// Gets or sets the <see cref="DeviceErrorCodes"/> value describing the failure.
	/// </summary>
	/// <value>A code, or <see langword="null"/> when <see cref="Outcome"/> is <see cref="DeviceOutcome.Succeeded"/>.</value>
	public string? ErrorCode { get; init; }

	/// <summary>
	/// Gets or sets a short, bounded description of the failure. It never contains device output.
	/// </summary>
	/// <value>A message, or <see langword="null"/> when there was no failure.</value>
	public string? Error { get; init; }

	/// <summary>
	/// Gets or sets whether <see cref="Sha256"/> and the hashes of <see cref="Snapshots"/> are keyed hashes (HMAC-SHA256).
	/// </summary>
	/// <value><see langword="true"/> when the input asked for keyed hashes and every source was read with one; <see langword="false"/> otherwise (the default, and for a failed backup).</value>
	public bool KeyedHash { get; init; }

	/// <summary>
	/// Gets or sets the hash of the first requested source, the value to store as the next <c>PreviousSha256</c>.
	/// </summary>
	/// <value>An upper-case hex SHA-256, or <see langword="null"/> when the backup failed.</value>
	public string? Sha256 { get; init; }

	/// <summary>
	/// Gets or sets the hash that the input supplied as the previous backup.
	/// </summary>
	/// <value>An upper-case hex SHA-256, or <see langword="null"/> when there was none.</value>
	public string? PreviousSha256 { get; init; }

	/// <summary>
	/// Gets or sets whether <see cref="Sha256"/> differs from <see cref="PreviousSha256"/>.
	/// </summary>
	/// <value><see langword="true"/> when they differ or there was no previous backup.</value>
	public bool Changed { get; init; }

	/// <summary>
	/// Gets or sets the snapshots that were read.
	/// </summary>
	/// <value>One snapshot per source that was read; empty when the backup failed before reading any.</value>
	public IReadOnlyList<ConfigBackupSnapshotV2> Snapshots { get; init; } = [];
}
