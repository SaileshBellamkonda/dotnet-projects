// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// The devices a <see cref="ComplianceListDevicesStepRequestV1"/> asked for.
/// </summary>
/// <param name="Devices">The devices, in the order of the source.</param>
public sealed record ComplianceListDevicesStepResultV1(IReadOnlyList<ComplianceDeviceV1> Devices) : BaseResult;
