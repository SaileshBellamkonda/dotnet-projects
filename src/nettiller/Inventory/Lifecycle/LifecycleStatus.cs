// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The support status of a device on the date of a report.
/// </summary>
/// <remarks>
/// <para>
/// The effective date is the earlier of <see cref="DeviceLifecycleRecord.EndOfSecurityUpdates"/> and <see cref="DeviceLifecycleRecord.EndOfSupport"/>. It is the last day the device is supported.
/// The end of sale and the end of software maintenance never decide the status.
/// </para>
/// </remarks>
public enum LifecycleStatus
{
	/// <summary>No lifecycle record matches the device, or the record has no effective date. It is never read as supported.</summary>
	Unknown = 0,

	/// <summary>The effective date is before the date of the report.</summary>
	Expired = 1,

	/// <summary>The effective date is not before the date of the report and not after the end of the warning window.</summary>
	ExpiringSoon = 2,

	/// <summary>The effective date is after the end of the warning window.</summary>
	Supported = 3,
}
