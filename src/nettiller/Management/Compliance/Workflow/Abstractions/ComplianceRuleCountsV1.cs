// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// The number of rules of a pack by how they came out for one device.
/// </summary>
/// <param name="Passed">The rules the configuration passed.</param>
/// <param name="Failed">The rules it failed.</param>
/// <param name="NotApplicable">The rules that are not meant for the device.</param>
/// <param name="Error">The rules that could not be decided, which never count as passed.</param>
public sealed record ComplianceRuleCountsV1(int Passed, int Failed, int NotApplicable, int Error);
