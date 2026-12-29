// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents a request to read the NETCONF capabilities of a device.
/// </summary>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 section 8.1. The activity only reads, so it is safe to deliver again.
/// </para>
/// </remarks>
/// <seealso cref="NetConfGetCapabilitiesActivityResultV1"/>
public sealed record NetConfGetCapabilitiesActivityRequestV1(DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
}
