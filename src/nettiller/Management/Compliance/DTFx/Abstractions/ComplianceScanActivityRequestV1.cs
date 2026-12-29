// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>
/// Asks for the scan of one device.
/// </summary>
/// <param name="Source">The name of the registered inventory source.</param>
/// <param name="Device">The name of the device in that source.</param>
/// <param name="IdempotencyKey">
/// The key under which the scan sink receives the result. The orchestration sets it, so that an activity delivered again sends
/// the same key.
/// </param>
public sealed record ComplianceScanActivityRequestV1(string Source, string Device, string IdempotencyKey) : BaseInput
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

	/// <summary>Gets what the archive held before this scan, or <see langword="null"/> when the caller did not read it.</summary>
	/// <remarks>
	/// The activity compares the captured version with it, so that an activity delivered again still says that the scan added a
	/// version. Without it the result says what the archive answered to the last delivery, which is
	/// <see cref="ComplianceCaptureStatus.Unchanged"/> when an earlier delivery had already added the version.
	/// </remarks>
	public ComplianceReadBaselineActivityResultV1? Baseline { get; init; }
}
