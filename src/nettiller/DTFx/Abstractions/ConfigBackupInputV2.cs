// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the input of the <see cref="NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_NAME"/> orchestration, which
/// reads a device's configuration and reports whether it changed.
/// </summary>
/// <param name="Target">The device to back up. Its <see cref="DeviceTargetV2.ServiceKey"/> selects the credential domain.</param>
/// <remarks>
/// <para>
/// The orchestration reads each requested source with the read-only <c>NetTiller/Config/Get</c> activity, so transient
/// failures are retried according to <see cref="Retry"/>. It returns a <see cref="ConfigBackupResultV2"/> and never
/// faults on a device-level failure.
/// </para>
/// <para>
/// The configuration text returned by the activity is redacted and capped by the worker. By default the orchestration
/// keeps only hashes in its result; the redacted text remains in the activity's history entry.
/// </para>
/// </remarks>
public sealed record ConfigBackupInputV2(DeviceTargetV2 Target) : BaseInput
{
	/// <summary>
	/// Gets or sets which configurations to read, in order.
	/// </summary>
	/// <value>One or more sources. Defaults to <see cref="DeviceConfigSource.Running"/> only.</value>
	public IReadOnlyList<DeviceConfigSource> Sources { get; init; } = [DeviceConfigSource.Running];

	/// <summary>
	/// Gets or sets the hash of the previous backup, to decide whether the configuration changed.
	/// </summary>
	/// <value>An upper-case hex SHA-256, or <see langword="null"/> when there is no previous backup.</value>
	public string? PreviousSha256 { get; init; }

	/// <summary>
	/// Gets or sets whether the redacted configuration text is included in the result.
	/// </summary>
	/// <value><see langword="true"/> to include it. Defaults to <see langword="false"/>.</value>
	public bool IncludeText { get; init; }

	/// <summary>
	/// Gets or sets whether the hashes of the result are keyed hashes (HMAC-SHA256) instead of plain SHA-256.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to ask for keyed hashes. Defaults to <see langword="false"/>. A plain hash of a configuration that holds secrets lets anyone who reads the history test a guess of a weak secret
	/// offline. The input carries the flag only: the key belongs to the worker (<c>NetTillerActivityOptions.ConfigHashKey</c>), because an input is written to the history. A worker without a key fails the backup with
	/// <see cref="DeviceErrorCodes.UNSUPPORTED"/> before the device is contacted. Hashes made with different keys, or one with a key and one without, are not comparable, so keep <see cref="PreviousSha256"/> of the same kind.
	/// </value>
	public bool KeyedHash { get; init; }

	/// <summary>
	/// Gets or sets the retry policy for the read activities.
	/// </summary>
	/// <value>A <see cref="DeviceRetryPolicyV2"/>, or <see langword="null"/> for the default policy.</value>
	public DeviceRetryPolicyV2? Retry { get; init; }
}
