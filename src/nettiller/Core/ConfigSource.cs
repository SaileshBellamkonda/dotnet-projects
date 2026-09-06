// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Identifies which stored configuration to read from a device.
/// </summary>
/// <remarks>
/// <para>
/// The value is passed to <see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/> and
/// <see cref="DeviceSession.GetConfigAsync(ConfigSource, CancellationToken)"/>. The device driver maps it to the display command of its platform, for example <c>show
/// startup-config</c> on Cisco IOS or <c>display saved-configuration</c> on Huawei VRP.
/// </para>
/// <para>
/// A driver that cannot display the requested source raises a <see cref="DeviceUnsupportedException"/>. The workflow contracts carry their own copy of this enumeration
/// (<c>DeviceConfigSource</c>) and the workflow steps translate it, so the contracts stay independent of Core.
/// </para>
/// </remarks>
public enum ConfigSource
{
	/// <summary>The running (active) configuration.</summary>
	Running = 0,

	/// <summary>The startup (persisted) configuration.</summary>
	Startup = 1,
}
