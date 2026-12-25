// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>
/// The devices a <see cref="ComplianceListDevicesActivityRequestV1"/> asked for.
/// </summary>
/// <param name="Devices">The devices, in the order of the source.</param>
public sealed record ComplianceListDevicesActivityResultV1(IReadOnlyList<ComplianceDeviceV1> Devices) : BaseResult;
