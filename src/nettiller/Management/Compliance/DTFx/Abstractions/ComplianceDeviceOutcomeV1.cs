// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>
/// How the scan of one device ended in an orchestration.
/// </summary>
/// <param name="Device">The name of the device in the inventory source.</param>
/// <param name="Outcome">Whether the device was scanned. A device that failed rules was scanned.</param>
public sealed record ComplianceDeviceOutcomeV1(string Device, DeviceOutcome Outcome)
{
	/// <summary>Gets the credential domain that scanned the device, or <see langword="null"/> for the default domain.</summary>
	public string? CredentialDomain { get; init; }

	/// <summary>Gets the code of the failure, or <see langword="null"/> for a device that was scanned. A message is not kept.</summary>
	public string? ErrorCode { get; init; }

	/// <summary>Gets what the scan found, or <see langword="null"/> for a device that failed.</summary>
	public ComplianceScanV1? Scan { get; init; }
}
