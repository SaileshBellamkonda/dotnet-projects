// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request to read a network device's configuration.
/// </summary>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The input of the configuration read activity (<see cref="INetTillerConfigActivities.GetConfigV2Async"/>), which returns a <see cref="DeviceConfigSnapshotV2"/>: the
/// redacted text and a hash of the full configuration. The activity is read-only, so a transient failure can be retried; the backup orchestrations use it that way.
/// <see cref="Connection"/> can redirect the request to another host, port, or device type but never carries credentials.
/// </para>
/// </remarks>
/// <seealso cref="DeviceConfigSnapshotV2"/>
public sealed record DeviceGetConfigRequestV2(DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets or sets which configuration to read.
	/// </summary>
	/// <value>A <see cref="DeviceConfigSource"/> value. Defaults to <see cref="DeviceConfigSource.Running"/>.</value>
	public DeviceConfigSource Source { get; init; } = DeviceConfigSource.Running;

	/// <summary>
	/// Gets or sets whether the hash of the snapshot is a keyed hash (HMAC-SHA256) instead of a plain SHA-256.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to ask for the keyed hash. Defaults to <see langword="false"/>. The request carries the flag only: the key belongs to the worker
	/// (<c>NetTillerActivityOptions.ConfigHashKey</c>), because a request is written to the history of the orchestration. A worker without a key fails the request with
	/// <see cref="DeviceErrorCodes.UNSUPPORTED"/> before the device is contacted.
	/// </value>
	public bool KeyedHash { get; init; }
}
