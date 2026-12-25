// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// The input of the workflow that scans the devices of an inventory source.
/// </summary>
/// <param name="Source">The name of the registered inventory source.</param>
public sealed record ComplianceFleetScanInputV1(string Source) : BaseInput
{
	/// <summary>Gets the credential domain whose steps list the inventory; <see langword="null"/> for the default domain.</summary>
	/// <remarks>It only names who lists. Each listed device is scanned by the steps of its own domain.</remarks>
	public string? ListingDomain { get; init; }

	/// <summary>Gets the sites of which a device has to have one; empty for every site.</summary>
	public IReadOnlyList<string> Sites { get; init; } = [];

	/// <summary>Gets the roles of which a device has to have one; empty for every role.</summary>
	public IReadOnlyList<string> Roles { get; init; } = [];

	/// <summary>Gets the tags of which a device has to carry one; empty for every device.</summary>
	public IReadOnlyList<string> Tags { get; init; } = [];

	/// <summary>Gets the configuration to read.</summary>
	public DeviceConfigSource ConfigSource { get; init; } = DeviceConfigSource.Running;

	/// <summary>Gets the id of the rule pack to check the configurations against, or <see langword="null"/> for none.</summary>
	public string? RulePackId { get; init; }

	/// <summary>Gets what to compare each configuration with.</summary>
	public ComplianceDriftMode DriftMode { get; init; } = ComplianceDriftMode.AgainstPrevious;

	/// <summary>Gets whether the result carries the evidence of failed rules. A host that does not allow it sends none.</summary>
	public bool IncludeEvidence { get; init; }

	/// <summary>Gets how a scan step is retried, or <see langword="null"/> for the default policy.</summary>
	public DeviceRetryPolicyV2? Retry { get; init; }

	/// <summary>Gets the most devices scanned at once.</summary>
	public int MaxParallel { get; init; } = NetTillerWorkflowConstants.DEFAULT_MAX_PARALLEL;

	/// <summary>Gets whether the other devices are still scanned after one failed.</summary>
	public bool ContinueOnDeviceFailure { get; init; } = true;

	/// <summary>Gets the share of failed devices, in percent, above which the scan stops.</summary>
	public int MaxFailurePercent { get; init; } = 100;

	/// <summary>Gets the number of devices scanned before the workflow continues as new.</summary>
	public int ContinueAsNewEvery { get; init; } = NetTillerWorkflowConstants.DEFAULT_CONTINUE_AS_NEW_EVERY;

	/// <summary>Gets the listed devices that an earlier execution of this run carried over; <see langword="null"/> to list them.</summary>
	/// <remarks>Set by the workflow when it continues as new. A start request that sets it fails the workflow.</remarks>
	public IReadOnlyList<ComplianceDeviceV1>? Devices { get; init; }

	/// <summary>Gets what earlier executions of this run have done, or <see langword="null"/> at the start.</summary>
	/// <remarks>Set by the workflow when it continues as new. A start request that sets it fails the workflow.</remarks>
	public ComplianceFleetScanSummaryV1? Progress { get; init; }
}
