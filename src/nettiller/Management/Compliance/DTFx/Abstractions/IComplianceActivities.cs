// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>
/// The Durable Task activities of the compliance pack: they list the devices of an inventory source, read what the archive holds
/// for one of them and scan it.
/// </summary>
/// <remarks>
/// <para>
/// A request names an inventory source and a device, never a host, a port or a credential. The activity that runs it takes
/// the address from the inventory and the credentials from the registration of its credential domain. It refuses a
/// device of another domain than the one it is registered for, and never uses another domain instead.
/// </para>
/// <para>
/// No result holds a host, a credential or the text of a configuration. The one exception is the evidence of a failed
/// rule, redacted and capped, when the request asks for it and the host allows it.
/// </para>
/// <para>
/// An activity contract takes no cancellation token: the Durable Task worker passes none, so the activity timeout of the
/// credential domain is the only bound on how long it runs. A failure is raised as a
/// <see cref="DurableTaskFailureException"/> whose reason starts with <c>[NT:&lt;Code&gt;]</c>.
/// </para>
/// <para>
/// The engine can deliver an activity more than once. No activity changes a device. The scan activity does write: the archive takes
/// no second copy of an unchanged configuration, and the scan sink receives the same idempotency key again. A delivery
/// that follows a failed one finds the version already archived, so the caller reads the baseline first and passes it in
/// <see cref="ComplianceScanActivityRequestV1.Baseline"/> for the result to say that the scan added it.
/// </para>
/// </remarks>
public interface IComplianceActivities
{
	/// <summary>Lists the devices of an inventory source that pass the filters of the request.</summary>
	/// <param name="request">The source and the filters.</param>
	/// <returns>A task that returns the name and the credential domain of each device.</returns>
	/// <remarks>The activity fails when the source is unknown, when no device passes and when more than <see cref="ComplianceActivityConstants.MAX_FLEET_DEVICES"/> do.</remarks>
	[Activity(Name = ComplianceActivityConstants.ACT_LIST_DEVICES_NAME, Version = ComplianceActivityConstants.ACT_LIST_DEVICES_VERSION)]
	Task<ComplianceListDevicesActivityResultV1> ListDevicesAsync(ComplianceListDevicesActivityRequestV1 request);

	/// <summary>Reads the latest version that the archive holds for one device. The device is not contacted.</summary>
	/// <param name="request">The device and the configuration that is going to be scanned.</param>
	/// <returns>A task that returns the id of that version, if there is one.</returns>
	[Activity(Name = ComplianceActivityConstants.ACT_READ_BASELINE_NAME, Version = ComplianceActivityConstants.ACT_READ_BASELINE_VERSION)]
	Task<ComplianceReadBaselineActivityResultV1> ReadBaselineAsync(ComplianceReadBaselineActivityRequestV1 request);

	/// <summary>Captures the configuration of one device into the archive, compares it and checks it against a rule pack.</summary>
	/// <param name="request">The device and what to do with its configuration.</param>
	/// <returns>A task that returns what the scan found.</returns>
	[Activity(Name = ComplianceActivityConstants.ACT_SCAN_NAME, Version = ComplianceActivityConstants.ACT_SCAN_VERSION)]
	Task<ComplianceScanActivityResultV1> ScanAsync(ComplianceScanActivityRequestV1 request);
}
