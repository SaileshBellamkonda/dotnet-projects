// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// Represents a request to read the capabilities and the YANG modules of the RESTCONF server of a device.
/// </summary>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case.</param>
/// <remarks>
/// <para>
/// Specification: RFC 8040 sections 3.3.3 and 9, and RFC 8525 section 3. The activity only reads, so it is safe to deliver again. The request is credential-free by construction: the account and every secret come from the options of the credential
/// domain that the activities are registered for, and <see cref="Connection"/> can only redirect where the request goes (see <see cref="DeviceConnectionOverrideV2"/>).
/// </para>
/// </remarks>
/// <seealso cref="RestConfGetCapabilitiesActivityResultV1"/>
public sealed record RestConfGetCapabilitiesActivityRequestV1(DeviceConnectionOverrideV2? Connection = null) : BaseInput;
