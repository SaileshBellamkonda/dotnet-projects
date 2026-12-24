// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// The answer to a <see cref="ComplianceScanStepRequestV1"/>. A device that cannot be scanned fails the step instead.
/// </summary>
/// <param name="Scan">What the scan found.</param>
public sealed record ComplianceScanStepResultV1(ComplianceScanV1 Scan) : BaseResult;
