// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// What the lease observer has counted: the numbers the health checks of the device slots read.
/// </summary>
/// <remarks>
/// <para>
/// The numbers are sums over every device and credential domain of the process, and hold counts and durations only: no device key, host or credential. <see cref="HeldSlots"/>, <see cref="CapacitySlots"/>,
/// <see cref="Devices"/>, <see cref="DevicesAtCapacity"/> and <see cref="Waiters"/> describe this moment; <see cref="Granted"/>, <see cref="BusyRejections"/> and <see cref="LostLeases"/> are totals since the start of the
/// process; the two <c>InWindow</c> counts cover the window that was asked for.
/// </para>
/// </remarks>
/// <param name="Devices">The devices that have at least one slot held.</param>
/// <param name="DevicesAtCapacity">The devices whose held slots reach the capacity the first holder saw.</param>
/// <param name="HeldSlots">The slots held now.</param>
/// <param name="CapacitySlots">The capacity of the devices that have a slot held, summed.</param>
/// <param name="Waiters">The acquisitions that were not granted at once and are still waiting.</param>
/// <param name="Granted">The leases granted.</param>
/// <param name="BusyRejections">The acquisitions that failed because the slots did not become free in time.</param>
/// <param name="LostLeases">The leases that the coordinator reported lost while a caller still held them.</param>
/// <param name="BusyInWindow">The busy rejections within the window.</param>
/// <param name="LostInWindow">The lost leases within the window.</param>
/// <param name="SinceProgress">The time since a lease was last granted or released anywhere, or since a caller began to wait while none was held up; a gate that works moves this back to zero all the time.</param>
public readonly record struct NetTillerLeaseCounts(
	int Devices,
	int DevicesAtCapacity,
	long HeldSlots,
	long CapacitySlots,
	long Waiters,
	long Granted,
	long BusyRejections,
	long LostLeases,
	long BusyInWindow,
	long LostInWindow,
	TimeSpan SinceProgress);
