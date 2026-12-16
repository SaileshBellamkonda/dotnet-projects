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
/// Entries are deliberately small (no command output, no configuration text) because a fleet orchestration carries all
/// of them through <c>ContinueAsNew</c>. Entries are listed in the order of the input target list.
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
	/// Gets or sets the device's command batch result, kept only when a run was asked to include outputs.
	/// </summary>
	/// <value>A batch result, or <see langword="null"/> (the default).</value>
	public DeviceCommandBatchResultV2? Commands { get; init; }
}
