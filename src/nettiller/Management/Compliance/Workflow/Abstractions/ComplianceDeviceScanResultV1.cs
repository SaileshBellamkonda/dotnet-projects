// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// The result of the workflow that scans one device.
/// </summary>
/// <param name="Device">How the scan of the device ended.</param>
public sealed record ComplianceDeviceScanResultV1(ComplianceDeviceOutcomeV1 Device) : BaseResult;
