// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// The figures of a fleet scan and the outcome of each device that was tried.
/// </summary>
/// <param name="Total">The number of devices the scan set out to cover.</param>
/// <param name="Devices">The outcomes of the devices that were tried.</param>
public sealed record ComplianceFleetScanSummaryV1(int Total, IReadOnlyList<ComplianceDeviceOutcomeV1> Devices)
{
	/// <summary>Gets the number of devices that were scanned.</summary>
	public int Succeeded { get; init; }

	/// <summary>Gets the number of devices that failed.</summary>
	public int Failed { get; init; }

	/// <summary>Gets the number of devices that were not tried because the scan stopped early.</summary>
	public int NotAttempted { get; init; }

	/// <summary>Gets whether the scan stopped early.</summary>
	public bool Aborted { get; init; }

	/// <summary>Gets why the scan stopped early, or <see langword="null"/>.</summary>
	public string? AbortReason { get; init; }
}
