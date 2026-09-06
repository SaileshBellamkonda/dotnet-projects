// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// What the session pool has counted: the numbers a health check of the pool reads.
/// </summary>
/// <remarks>
/// <para>
/// The counts are totals since the start of the process, except <see cref="Idle"/> and <see cref="InUse"/>, which are
/// the sessions in those states now. All are zero while the pool is off. The numbers are not tagged: they are the sum
/// over every device type and credential domain that shares the telemetry.
/// </para>
/// </remarks>
/// <param name="Idle">The sessions that wait in the pool.</param>
/// <param name="InUse">The pooled sessions that a call holds now.</param>
/// <param name="Hits">The calls that took a pooled session.</param>
/// <param name="Misses">The calls that found no usable pooled session and connected anew.</param>
/// <param name="Evictions">The idle sessions the pool closed on its own.</param>
/// <param name="Discards">The sessions a call gave back that the pool closed instead of keeping.</param>
/// <param name="HealthCheckFailures">The pooled sessions that did not answer the health check of a reuse.</param>
public readonly record struct NetTillerPoolCounts(long Idle, long InUse, long Hits, long Misses, long Evictions, long Discards, long HealthCheckFailures);
