// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Builds the counts of a snapshot from the numbers a test names, with zero for the rest.
/// </summary>
internal static class HealthNumbers
{
	/// <summary>Builds the counts of the session pool.</summary>
	/// <param name="idle">The sessions that wait in the pool.</param>
	/// <param name="inUse">The pooled sessions that a call holds.</param>
	/// <param name="hits">The calls that took a pooled session.</param>
	/// <param name="misses">The calls that found no usable pooled session.</param>
	/// <param name="evictions">The idle sessions the pool closed on its own.</param>
	/// <param name="discards">The sessions the pool closed instead of keeping.</param>
	/// <param name="healthCheckFailures">The pooled sessions that did not answer.</param>
	/// <returns>The counts.</returns>
	internal static NetTillerPoolCounts Pool(long idle = 0, long inUse = 0, long hits = 0, long misses = 0, long evictions = 0, long discards = 0, long healthCheckFailures = 0) =>
		new(idle, inUse, hits, misses, evictions, discards, healthCheckFailures);

	/// <summary>Builds the counts of the device slots.</summary>
	/// <param name="devices">The devices that have a slot held.</param>
	/// <param name="devicesAtCapacity">The devices whose held slots reach their capacity.</param>
	/// <param name="heldSlots">The slots held now.</param>
	/// <param name="capacitySlots">The capacity of the devices that have a slot held.</param>
	/// <param name="waiters">The acquisitions that wait.</param>
	/// <param name="granted">The leases granted.</param>
	/// <param name="busyRejections">The acquisitions that failed because the device stayed busy.</param>
	/// <param name="lostLeases">The leases that were lost.</param>
	/// <param name="busyInWindow">The busy rejections within the window.</param>
	/// <param name="lostInWindow">The lost leases within the window.</param>
	/// <param name="sinceProgress">The time since a lease was last granted or released.</param>
	/// <returns>The counts.</returns>
	internal static NetTillerLeaseCounts Leases(
		int devices = 0,
		int devicesAtCapacity = 0,
		long heldSlots = 0,
		long capacitySlots = 0,
		long waiters = 0,
		long granted = 0,
		long busyRejections = 0,
		long lostLeases = 0,
		long busyInWindow = 0,
		long lostInWindow = 0,
		TimeSpan sinceProgress = default) =>
		new(devices, devicesAtCapacity, heldSlots, capacitySlots, waiters, granted, busyRejections, lostLeases, busyInWindow, lostInWindow, sinceProgress);
}
