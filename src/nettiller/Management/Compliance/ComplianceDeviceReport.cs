// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The results of one rule pack for the configuration of one device.
/// </summary>
public sealed record ComplianceDeviceReport
{
	/// <summary>Gets the archive key of the device.</summary>
	public required string DeviceKey { get; init; }

	/// <summary>Gets one result for each rule of the pack, in the order of the pack.</summary>
	public required IReadOnlyList<ComplianceRuleResult> Results { get; init; }
}
