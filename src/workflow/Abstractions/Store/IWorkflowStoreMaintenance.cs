// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Optional periodic upkeep a provider needs to stay healthy.
/// </summary>
/// <remarks>
/// Separate from <see cref="IWorkflowStore"/> because most providers need nothing here, and a store should not
/// have to implement an empty method to say so. A host that finds its store implements this schedules the call;
/// one that does not, does nothing.
/// </remarks>
public interface IWorkflowStoreMaintenance
{
	/// <summary>Runs one round of upkeep — provisioning and reclaiming whatever storage the provider partitions its data across.</summary>
	/// <param name="cancellationToken">A token to observe while running.</param>
	/// <returns>
	/// A task completing with <see langword="true"/> once this call has run the round, or with <see langword="false"/>,
	/// having done nothing, when another round is already running against the same storage.
	/// </returns>
	/// <remarks>
	/// Safe to call concurrently from several hosts and safe to skip; missing a round degrades performance rather
	/// than correctness. A provider that runs one round at a time answers <see langword="false"/> to the others at once
	/// rather than making them wait. Expired leases are <em>not</em> reclaimed here — a claim reclaims them on the spot,
	/// so work never waits on a maintenance round to become available again.
	/// <para>
	/// <strong>A provider must never remove data still reachable by a non-terminal instance.</strong> This is the
	/// guarantee that makes bulk reclamation safe at all: an implementation that drops whole partitions is
	/// correct only while it can prove nothing live is inside one.
	/// </para>
	/// </remarks>
	Task<bool> RunMaintenanceAsync(CancellationToken cancellationToken = default);
}
