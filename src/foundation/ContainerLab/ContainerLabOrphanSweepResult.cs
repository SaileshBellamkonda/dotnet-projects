// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab;

/// <summary>
/// The outcome of a <see cref="ContainerLabOrphanSweeper.SweepOrphansAsync(CancellationToken)"/> run.
/// </summary>
/// <remarks>
/// Reports only what was actually removed: a container or network that failed to remove (already gone, still in
/// use) is silently excluded rather than reported as an error, matching <see cref="ContainerLabOrphanSweeper"/>'s
/// own best-effort philosophy. A lab that is in use (its helper container is alive) is never swept, so nothing of it appears here.
/// </remarks>
/// <seealso cref="ContainerLabOrphanSweeper"/>
public sealed record ContainerLabOrphanSweepResult
{
	/// <summary>Gets the IDs of the containers this sweep removed.</summary>
	/// <value>Every container of an orphaned lab (one with no live helper container) that was force-removed — its node containers, and its helper container when that was left behind in a non-running state; empty when no lab was orphaned or none could be removed.</value>
	public required IReadOnlyList<string> RemovedContainerIds { get; init; }

	/// <summary>Gets the IDs of the networks this sweep removed.</summary>
	/// <value>Every default management network (<c>clab-mgmt-&lt;labId&gt;</c>) belonging to an orphaned lab this sweep confirmed it owns, that was removed; empty when no lab was orphaned or none could be removed.</value>
	public required IReadOnlyList<string> RemovedNetworkIds { get; init; }
}
