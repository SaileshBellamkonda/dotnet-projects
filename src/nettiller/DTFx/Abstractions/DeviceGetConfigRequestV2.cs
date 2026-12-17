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
}
