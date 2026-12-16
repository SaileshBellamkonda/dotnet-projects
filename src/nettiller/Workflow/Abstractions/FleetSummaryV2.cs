// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Summarizes the progress or the outcome of a fleet workflow, and is the state it carries through
/// <c>ContinueAsNew</c>.
/// </summary>
/// <param name="Total">The number of devices in the input target list.</param>
/// <param name="Devices">One entry per processed device, in input order. Devices that were not attempted have no entry.</param>
/// <remarks>
/// <para>
/// The list is bounded because the input target list is capped at <see cref="NetTillerWorkflowConstants.MAX_FLEET_TARGETS"/>.
/// The devices that were not attempted are exactly the input targets after the first <c>Devices.Count</c> ones.
/// </para>
/// </remarks>
public sealed record FleetSummaryV2(int Total, IReadOnlyList<FleetDeviceEntryV2> Devices)
{
	/// <summary>
	/// Gets or sets the number of devices whose entry is not failed.
	/// </summary>
	/// <value>A count.</value>
	public int Succeeded { get; init; }

	/// <summary>
	/// Gets or sets the number of devices whose entry is failed.
	/// </summary>
	/// <value>A count.</value>
	public int Failed { get; init; }

	/// <summary>
	/// Gets or sets the number of devices that were never attempted because the run stopped early.
	/// </summary>
	/// <value>A count. Zero while the run is in progress and when it completed normally.</value>
	public int NotAttempted { get; init; }

	/// <summary>
	/// Gets or sets whether the run stopped early because the failure budget was exceeded or a canary failed.
	/// </summary>
	/// <value><see langword="true"/> when the run was aborted.</value>
	public bool Aborted { get; init; }

	/// <summary>
	/// Gets or sets a short description of why the run was aborted.
	/// </summary>
	/// <value>A message, or <see langword="null"/> when the run was not aborted.</value>
	public string? AbortReason { get; init; }

	/// <summary>
	/// Gets or sets the number of non-canary waves that have completed (push flows).
	/// </summary>
	/// <value>A count.</value>
	public int WavesCompleted { get; init; }
}
