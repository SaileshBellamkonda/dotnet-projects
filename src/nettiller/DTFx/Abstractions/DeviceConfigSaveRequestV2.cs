// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request to save a network device's running configuration to persistent storage.
/// </summary>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The input of the standalone save activity (<see cref="INetTillerConfigActivities.SaveConfigV2Async"/>), which persists the running configuration (for example with
/// <c>write memory</c>). A device type without a save command fails with <see cref="DeviceErrorCodes.UNSUPPORTED"/>; platforms that persist through the commit alone
/// (IOS-XR, Junos, PAN-OS) have none. <see cref="Connection"/> can redirect the request to another host, port, or device type but never carries credentials.
/// </para>
/// </remarks>
/// <seealso cref="DeviceConfigSaveResultV2"/>
public sealed record DeviceConfigSaveRequestV2(DeviceConnectionOverrideV2? Connection = null) : BaseInput;
