// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// The workflow steps of the compliance pack: they list the devices of an inventory source and scan one of them.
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
/// The engine can deliver a step more than once. Both steps only read the device, so a second delivery is safe: an
/// unchanged configuration adds no version to the archive, and the scan sink receives the same idempotency key.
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

	/// <summary>Captures the configuration of one device into the archive, compares it and checks it against a rule pack.</summary>
	/// <param name="request">The device and what to do with its configuration.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what the scan found.</returns>
	[Step(Name = ComplianceWorkflowConstants.STEP_SCAN_NAME, Version = ComplianceWorkflowConstants.STEP_SCAN_VERSION)]
	Task<ComplianceScanStepResultV1> ScanAsync(ComplianceScanStepRequestV1 request, CancellationToken cancellationToken = default);
}
