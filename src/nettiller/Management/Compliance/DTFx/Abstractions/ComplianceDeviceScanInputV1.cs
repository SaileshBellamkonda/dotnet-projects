// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>
/// The input of the orchestration that scans one device.
/// </summary>
/// <param name="Source">The name of the registered inventory source.</param>
/// <param name="Device">The name of the device in that source.</param>
public sealed record ComplianceDeviceScanInputV1(string Source, string Device) : BaseInput
{
	/// <summary>Gets the credential domain of the device, or <see langword="null"/> for the default domain.</summary>
	public string? CredentialDomain { get; init; }

	/// <summary>Gets the configuration to read.</summary>
	public DeviceConfigSource ConfigSource { get; init; } = DeviceConfigSource.Running;

	/// <summary>Gets the id of the rule pack to check the configuration against, or <see langword="null"/> for none.</summary>
	public string? RulePackId { get; init; }

	/// <summary>Gets what to compare the configuration with.</summary>
	public ComplianceDriftMode DriftMode { get; init; } = ComplianceDriftMode.AgainstPrevious;

	/// <summary>Gets whether the result carries the evidence of failed rules. A host that does not allow it sends none.</summary>
	public bool IncludeEvidence { get; init; }

	/// <summary>Gets how the scan activity is retried, or <see langword="null"/> for the default policy.</summary>
	public DeviceRetryPolicyV2? Retry { get; init; }
}
