// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Summarizes what happened to one device in a fleet orchestration.
/// </summary>
/// <param name="Name">The <see cref="DeviceTargetV2.Name"/> of the device.</param>
/// <param name="Outcome">
/// The name of the device's outcome: a <see cref="DeviceOutcome"/> name for run and backup flows, a
/// <see cref="ConfigPushOutcome"/> name for push flows.
/// </param>
/// <param name="Failed">
/// <see langword="true"/> when the outcome counts against the failure budget (<see cref="DeviceOutcome.Failed"/>,
/// <see cref="ConfigPushOutcome.RolledBack"/>, <see cref="ConfigPushOutcome.Failed"/>, <see cref="ConfigPushOutcome.NotApplied"/>, or
/// <see cref="ConfigPushOutcome.Unknown"/>).
/// </param>
/// <remarks>
/// Entries are deliberately small (no command output, and configuration text only when a fleet backup asks for it with <see cref="FleetBackupInputV2.IncludeText"/>) because a fleet
/// orchestration carries all of them through <c>ContinueAsNew</c>. Entries are listed in the order of the input target list.
/// </remarks>
public sealed record FleetDeviceEntryV2(string Name, string Outcome, bool Failed)
{
	/// <summary>
	/// Gets or sets the <see cref="DeviceErrorCodes"/> value for a failed device.
	/// </summary>
	/// <value>A code, or <see langword="null"/> when the device did not fail.</value>
	public string? ErrorCode { get; init; }

	/// <summary>
	/// Gets or sets the SHA-256 (upper-case hex) of the device's configuration before the change or, for a backup, the
	/// previous backup.
	/// </summary>
	/// <value>A hash, or <see langword="null"/> when none applies.</value>
	public string? BeforeSha256 { get; init; }

	/// <summary>
	/// Gets or sets the SHA-256 (upper-case hex) of the device's configuration after the change or, for a backup, the
	/// captured configuration.
	/// </summary>
	/// <value>A hash, or <see langword="null"/> when none applies.</value>
	public string? AfterSha256 { get; init; }

	/// <summary>
	/// Gets or sets whether a backup found the configuration different from the previous backup.
	/// </summary>
	/// <value>The flag for backup flows, or <see langword="null"/> for other flows.</value>
	public bool? Changed { get; init; }

	/// <summary>
	/// Gets or sets the redacted configuration text a fleet backup captured, kept only when the backup was asked to include it.
	/// </summary>
	/// <value>
	/// The text of the first requested source, the one <see cref="AfterSha256"/> is the hash of, or <see langword="null"/> (the default, and for a device that failed). The text may be
	/// cut by the worker's configuration limit, and the hash is of the text before the cut.
	/// </value>
	public string? Text { get; init; }

	/// <summary>
	/// Gets or sets whether <see cref="BeforeSha256"/> and <see cref="AfterSha256"/> of a backup are keyed hashes (HMAC-SHA256).
	/// </summary>
	/// <value><see langword="true"/> when the fleet backup asked for keyed hashes and the device was read with one; <see langword="false"/> otherwise (the default, and for a failed device).</value>
	public bool KeyedHash { get; init; }

	/// <summary>
	/// Gets or sets whether the device may be in a state that the outcome does not describe, so that it needs a look before anything is sent to it again.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when a push ended <see cref="ConfigPushOutcome.Failed"/> with <see cref="ConfigPushResultV2.PartiallyApplied"/>, ended <see cref="ConfigPushOutcome.Unknown"/>,
	/// or when the child failed with <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/> or with a reason that says the device may hold part of the change; otherwise <see langword="false"/>.
	/// A clean failure, a rollback that restored the device and a commit proven not to be in effect (<see cref="ConfigPushOutcome.NotApplied"/>) are not uncertain.
	/// </value>
	public bool Uncertain { get; init; }

	/// <summary>
	/// Gets or sets the device's command batch result, kept only when a run was asked to include outputs.
	/// </summary>
	/// <value>A batch result, or <see langword="null"/> (the default).</value>
	public DeviceCommandBatchResultV2? Commands { get; init; }
}
