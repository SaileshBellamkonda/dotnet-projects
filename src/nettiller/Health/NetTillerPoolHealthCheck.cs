// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The readiness check of the session pool: do the pooled sessions still answer?
/// </summary>
/// <remarks>
/// <para>
/// A reuse is a call that took a pooled session; it works when the session answers the health check of a reuse (Enter, a prompt within a second) and fails when it does not, and a call whose session failed connects
/// anew. The check judges the share of failed reuses within <see cref="NetTillerHealthOptions.Window"/>: <see cref="NetTillerHealthOptions.PoolFailureDegradedPercent"/> degrades the pool and
/// <see cref="NetTillerHealthOptions.PoolFailureUnhealthyPercent"/> fails it, once there are <see cref="NetTillerHealthOptions.PoolMinimumReuses"/> reuses to judge by. A pool that is off, or idle, has no reuse and is healthy.
/// </para>
/// <para>
/// The data holds counts only: the pooled sessions that wait (<c>idle</c>) and are held (<c>inUse</c>), the totals of the calls that took a pooled session (<c>hits</c>), did not find one (<c>misses</c>), the sessions the
/// pool closed on its own (<c>evictions</c>) or instead of keeping (<c>discards</c>), the sessions that did not answer (<c>healthCheckFailures</c>), and the reuses and failed reuses of the window (<c>windowReuses</c>,
/// <c>windowReuseFailures</c>).
/// </para>
/// </remarks>
/// <param name="source">The source of the snapshots, which are those of the telemetry of this process.</param>
/// <param name="options">The options; the check reads the ones without a name.</param>
internal sealed class NetTillerPoolHealthCheck(IHealthSource source, IOptionsMonitor<NetTillerHealthOptions> options) : IHealthCheck
{
	/// <summary>The description of a pool that works.</summary>
	internal const string HEALTHY = "Pooled sessions answer the health check of a reuse.";

	/// <summary>The description of a pool whose sessions often do not answer.</summary>
	internal const string DEGRADED = "Many pooled sessions did not answer the health check of a reuse.";

	/// <summary>The description of a pool whose sessions mostly do not answer.</summary>
	internal const string FAILING = "Most pooled sessions did not answer the health check of a reuse.";

	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!NetTillerHealthResult.TryGetOptions(options, Options.DefaultName, context, out NetTillerHealthOptions? settings, out HealthCheckResult invalid))
		{
			return Task.FromResult(invalid);
		}

		NetTillerHealthSnapshot snapshot = source.Read(settings.Window);
		NetTillerPoolCounts pool = snapshot.Pool;
		long hits = snapshot.PoolHitsWithin;
		long failures = snapshot.PoolFailuresWithin;
		long reuses = hits + failures;
		HealthStatus status = HealthStatus.Healthy;
		if (reuses >= settings.PoolMinimumReuses)
		{
			// Percentages are compared without division: failures / reuses >= percent / 100.
			status = failures * 100 >= settings.PoolFailureUnhealthyPercent * reuses
				? HealthStatus.Unhealthy
				: failures * 100 >= settings.PoolFailureDegradedPercent * reuses ? HealthStatus.Degraded : HealthStatus.Healthy;
		}

		Dictionary<string, object> data = new()
		{
			["idle"] = pool.Idle,
			["inUse"] = pool.InUse,
			["hits"] = pool.Hits,
			["misses"] = pool.Misses,
			["evictions"] = pool.Evictions,
			["discards"] = pool.Discards,
			["healthCheckFailures"] = pool.HealthCheckFailures,
			["windowReuses"] = reuses,
			["windowReuseFailures"] = failures,
		};
		string description = status switch
		{
			HealthStatus.Unhealthy => FAILING,
			HealthStatus.Degraded => DEGRADED,
			_ => HEALTHY,
		};
		return Task.FromResult(NetTillerHealthResult.Of(context, status, description, data));
	}
}
