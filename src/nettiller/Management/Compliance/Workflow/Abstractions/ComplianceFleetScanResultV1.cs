// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// The result of a fleet scan, on demand or scheduled.
/// </summary>
/// <param name="Summary">The figures and the outcome of each device.</param>
public sealed record ComplianceFleetScanResultV1(ComplianceFleetScanSummaryV1 Summary) : BaseResult;
