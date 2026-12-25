// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// The workflow steps of the compliance pack: they list the devices of an inventory source, read what the archive holds
/// for one of them and scan it.
/// </summary>
/// <remarks>
/// <para>
/// A request names an inventory source and a device, never a host, a port or a credential. The step that runs it takes
/// the address from the inventory and the credentials from the registration of its credential domain. It refuses a
/// device of another domain than the one it is registered for, and never uses another domain instead.
/// </para>
/// <para>
/// No result holds a host, a credential or the text of a configuration. The one exception is the evidence of a failed
/// rule, redacted and capped, when the request asks for it and the host allows it.
/// </para>
/// <para>
/// The engine can deliver a step more than once. No step changes a device. The scan step does write: the archive takes
/// no second copy of an unchanged configuration, and the scan sink receives the same idempotency key again. A delivery
/// that follows a failed one finds the version already archived, so the caller reads the baseline first and passes it in
/// <see cref="ComplianceScanStepRequestV1.Baseline"/> for the result to say that the scan added it.
/// </para>
/// </remarks>
public interface IComplianceSteps
{
	/// <summary>Lists the devices of an inventory source that pass the filters of the request.</summary>
	/// <param name="request">The source and the filters.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the name and the credential domain of each device.</returns>
	/// <remarks>The step fails when the source is unknown, when no device passes and when more than <see cref="ComplianceWorkflowConstants.MAX_FLEET_DEVICES"/> do.</remarks>
	[Step(Name = ComplianceWorkflowConstants.STEP_LIST_DEVICES_NAME, Version = ComplianceWorkflowConstants.STEP_LIST_DEVICES_VERSION)]
	Task<ComplianceListDevicesStepResultV1> ListDevicesAsync(ComplianceListDevicesStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Reads the latest version that the archive holds for one device. The device is not contacted.</summary>
	/// <param name="request">The device and the configuration that is going to be scanned.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the id of that version, if there is one.</returns>
	[Step(Name = ComplianceWorkflowConstants.STEP_READ_BASELINE_NAME, Version = ComplianceWorkflowConstants.STEP_READ_BASELINE_VERSION)]
	Task<ComplianceReadBaselineStepResultV1> ReadBaselineAsync(ComplianceReadBaselineStepRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Captures the configuration of one device into the archive, compares it and checks it against a rule pack.</summary>
	/// <param name="request">The device and what to do with its configuration.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what the scan found.</returns>
	[Step(Name = ComplianceWorkflowConstants.STEP_SCAN_NAME, Version = ComplianceWorkflowConstants.STEP_SCAN_VERSION)]
	Task<ComplianceScanStepResultV1> ScanAsync(ComplianceScanStepRequestV1 request, CancellationToken cancellationToken = default);
}
