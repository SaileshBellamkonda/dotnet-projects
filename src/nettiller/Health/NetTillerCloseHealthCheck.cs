// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The readiness check of the session closes: do the devices finish the close of a session in time?
/// </summary>
/// <remarks>
/// <para>
/// A close is abandoned when the device does not finish it within <see cref="NetTillerOptions.SessionCloseTimeout"/>; the slot of the session is released anyway, but a device that keeps not closing is hanging on its
/// management plane. The check grades the closes abandoned within <see cref="NetTillerHealthOptions.Window"/> against <see cref="NetTillerHealthOptions.AbandonedClosesDegradedAt"/> and
/// <see cref="NetTillerHealthOptions.AbandonedClosesUnhealthyAt"/>; an old abandoned close is forgotten once the window has passed.
/// </para>
/// <para>
/// The data holds counts only: the total (<c>abandonedCloses</c>), the closes of the window (<c>windowAbandonedCloses</c>) and the sessions open now (<c>activeSessions</c>).
/// </para>
/// </remarks>
/// <param name="source">The source of the snapshots, which are those of the telemetry of this process; a snapshot supplies the totals and the closes of the window.</param>
/// <param name="options">The options; the check reads the ones without a name.</param>
internal sealed class NetTillerCloseHealthCheck(IHealthSource source, IOptionsMonitor<NetTillerHealthOptions> options) : IHealthCheck
{
	/// <summary>The description when closes finish in time.</summary>
	internal const string HEALTHY = "Session closes finish within the close timeout.";

	/// <summary>The description when some closes were abandoned.</summary>
	internal const string DEGRADED = "Some session closes were abandoned within the window.";

	/// <summary>The description when many closes were abandoned.</summary>
	internal const string FAILING = "Many session closes were abandoned within the window.";

	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!NetTillerHealthResult.TryGetOptions(options, Options.DefaultName, context, out NetTillerHealthOptions? settings, out HealthCheckResult invalid))
		{
			return Task.FromResult(invalid);
		}

		NetTillerHealthSnapshot snapshot = source.Read(settings.Window);
		long recent = snapshot.AbandonedClosesWithin;
		HealthStatus status = NetTillerHealthResult.Grade(recent, settings.AbandonedClosesDegradedAt, settings.AbandonedClosesUnhealthyAt);
		Dictionary<string, object> data = new()
		{
			["abandonedCloses"] = snapshot.AbandonedCloses,
			["windowAbandonedCloses"] = recent,
			["activeSessions"] = snapshot.ActiveSessions,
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
