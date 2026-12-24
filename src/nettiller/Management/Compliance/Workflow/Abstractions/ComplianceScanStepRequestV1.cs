// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// Asks for the scan of one device.
/// </summary>
/// <param name="Source">The name of the registered inventory source.</param>
/// <param name="Device">The name of the device in that source.</param>
/// <param name="IdempotencyKey">
/// The key under which the scan sink receives the result. The workflow sets it, so that a step delivered again sends
/// the same key.
/// </param>
public sealed record ComplianceScanStepRequestV1(string Source, string Device, string IdempotencyKey) : BaseInput
{
	/// <summary>Gets the credential domain the caller expects the device to be in, or <see langword="null"/> for the default domain.</summary>
	public string? CredentialDomain { get; init; }

	/// <summary>Gets the configuration to read.</summary>
	public DeviceConfigSource ConfigSource { get; init; } = DeviceConfigSource.Running;

	/// <summary>Gets the id of the rule pack to check the configuration against, or <see langword="null"/> for none.</summary>
	public string? RulePackId { get; init; }

	/// <summary>Gets what to compare the configuration with.</summary>
	public ComplianceDriftMode DriftMode { get; init; } = ComplianceDriftMode.AgainstPrevious;

	/// <summary>Gets whether the result carries the evidence of failed rules. A host that does not allow it sends none.</summary>
	public bool IncludeEvidence { get; init; }
}
