// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// Asks which version the archive holds for one device before the device is scanned.
/// </summary>
/// <param name="Source">The name of the registered inventory source.</param>
/// <param name="Device">The name of the device in that source.</param>
public sealed record ComplianceReadBaselineStepRequestV1(string Source, string Device) : BaseInput
{
	/// <summary>Gets the credential domain the caller expects the device to be in, or <see langword="null"/> for the default domain.</summary>
	public string? CredentialDomain { get; init; }

	/// <summary>Gets the configuration the scan is going to read.</summary>
	public DeviceConfigSource ConfigSource { get; init; } = DeviceConfigSource.Running;
}
