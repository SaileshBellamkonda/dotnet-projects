// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The liveness check: can the engine still run an operation?
/// </summary>
/// <remarks>
/// <para>
/// The engine cannot run an operation when callers wait for a device slot and no slot has been granted or released anywhere for <see cref="NetTillerHealthOptions.GateStallAfter"/> (a gate that is stuck, for example a hold-and-wait
/// between operations that each hold a slot), or, when <see cref="NetTillerHealthOptions.SessionsInUseLimit"/> is set, when the sessions held from the session pool reach it (sessions that are taken and never given back). Anything
/// else, including a device that refuses, a pool that fails its health checks or a busy device, is not a reason to restart the process, so this check never reports it; the readiness checks do.
/// </para>
/// <para>
/// The data holds counts only: <c>waiters</c>, <c>heldSlots</c>, <c>stalledSeconds</c> (0 while nobody waits) and <c>sessionsInUse</c>.
/// </para>
/// </remarks>
/// <param name="source">The source of the snapshots, which are those of the telemetry of this process.</param>
/// <param name="options">The options; the check reads the ones without a name.</param>
internal sealed class NetTillerEngineHealthCheck(IHealthSource source, IOptionsMonitor<NetTillerHealthOptions> options) : IHealthCheck
{
	/// <summary>The description of a healthy engine.</summary>
	internal const string HEALTHY = "The engine can run operations.";

	/// <summary>The description of an engine whose gate is stuck.</summary>
	internal const string STALLED = "Callers wait for a device slot and no slot was granted or released within the stall limit.";

	/// <summary>The description of an engine whose pooled sessions reached the limit.</summary>
	internal const string EXHAUSTED = "The sessions held from the pool reached the limit.";

	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!NetTillerHealthResult.TryGetOptions(options, Options.DefaultName, context, out NetTillerHealthOptions? settings, out HealthCheckResult invalid))
		{
			return Task.FromResult(invalid);
		}

		NetTillerHealthSnapshot snapshot = source.Read(settings.Window);
		NetTillerLeaseCounts leases = snapshot.Leases;
		long inUse = snapshot.Pool.InUse;
		bool stalled = leases.Waiters > 0 && leases.SinceProgress >= settings.GateStallAfter;
		bool exhausted = settings.SessionsInUseLimit is { } limit && inUse >= limit;
		Dictionary<string, object> data = new()
		{
			["waiters"] = leases.Waiters,
			["heldSlots"] = leases.HeldSlots,
			["stalledSeconds"] = leases.Waiters > 0 ? (long)leases.SinceProgress.TotalSeconds : 0L,
			["sessionsInUse"] = inUse,
		};

		HealthCheckResult result = stalled
			? NetTillerHealthResult.Of(context, HealthStatus.Unhealthy, STALLED, data)
			: exhausted
				? NetTillerHealthResult.Of(context, HealthStatus.Unhealthy, EXHAUSTED, data)
				: NetTillerHealthResult.Of(context, HealthStatus.Healthy, HEALTHY, data);
		return Task.FromResult(result);
	}
}
