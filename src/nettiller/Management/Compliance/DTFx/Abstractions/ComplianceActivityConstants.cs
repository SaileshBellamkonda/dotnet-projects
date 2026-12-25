// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>
/// The names, versions and limits of the compliance activities and orchestrations, for a client that starts an orchestration without
/// referencing the implementation.
/// </summary>
/// <remarks>
/// A name never carries the service key. When the activities are registered for a credential domain with a service key, the
/// runtime name of an activity is prefixed with it, for example <c>lab/ManagementCompliance/Scan</c>. A change of behavior
/// ships as a new version beside the released one.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class ComplianceActivityConstants
{
	/// <summary>The name of the activity that lists the devices of an inventory source.</summary>
	public const string ACT_LIST_DEVICES_NAME = "ManagementCompliance/ListDevices";

	/// <summary>The version of the list activity.</summary>
	public const string ACT_LIST_DEVICES_VERSION = "V1";

	/// <summary>The name of the activity that reads what the archive holds for a device before its scan.</summary>
	public const string ACT_READ_BASELINE_NAME = "ManagementCompliance/ReadBaseline";

	/// <summary>The version of the baseline activity.</summary>
	public const string ACT_READ_BASELINE_VERSION = "V1";

	/// <summary>The name of the activity that scans one device.</summary>
	public const string ACT_SCAN_NAME = "ManagementCompliance/Scan";

	/// <summary>The version of the scan activity.</summary>
	public const string ACT_SCAN_VERSION = "V1";

	/// <summary>The name of the orchestration that scans one device.</summary>
	public const string ORCH_DEVICE_SCAN_NAME = "ManagementCompliance/DeviceScan";

	/// <summary>The version of the device scan orchestration.</summary>
	public const string ORCH_DEVICE_SCAN_VERSION = "V1";

	/// <summary>The name of the orchestration that scans the devices of an inventory source.</summary>
	public const string ORCH_FLEET_SCAN_NAME = "ManagementCompliance/FleetScan";

	/// <summary>The version of the fleet scan orchestration.</summary>
	public const string ORCH_FLEET_SCAN_VERSION = "V1";

	/// <summary>The name of the orchestration that scans a fleet again and again.</summary>
	public const string ORCH_FLEET_SCHEDULED_SCAN_NAME = "ManagementCompliance/FleetScheduledScan";

	/// <summary>The version of the scheduled fleet scan orchestration.</summary>
	public const string ORCH_FLEET_SCHEDULED_SCAN_VERSION = "V1";

	/// <summary>The most devices one fleet scan takes.</summary>
	public const int MAX_FLEET_DEVICES = 500;

	/// <summary>The most ids of failed rules that the result of one device holds. The count of failed rules stays whole.</summary>
	public const int MAX_FAILED_RULE_IDS = 100;

	/// <summary>The most lines of evidence that the result of one device holds.</summary>
	public const int MAX_EVIDENCE_LINES = 20;
}
