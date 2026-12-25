// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// What a scan compares a configuration with.
/// </summary>
/// <remarks>Serialized by name.</remarks>
public enum ComplianceDriftMode
{
	/// <summary>Nothing: the scan reports no drift.</summary>
	None = 0,

	/// <summary>
	/// The version before the latest one in the archive. A configuration that did not change since the last scan adds no
	/// version, so this reports the last change again; <see cref="ComplianceScanV1.Capture"/> tells the two apart.
	/// </summary>
	AgainstPrevious = 1,

	/// <summary>The intended configuration that the host supplies for the device.</summary>
	AgainstIntended = 2,
}
