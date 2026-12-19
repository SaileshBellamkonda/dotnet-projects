// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the check grades the experimental per-protocol health

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The check of one endpoint protocol: it is unhealthy when too many of the operations, opens and connection tests of the protocol failed within the window. It judges the process as a whole, not one device; a probe of the
/// operation runner tells whether one device answers.
/// </summary>
internal sealed class NetTillerProtocolHealthCheck(IHealthSource source, IOptionsMonitor<NetTillerHealthOptions> options, string protocol) : IHealthCheck
{
	internal const string HEALTHY = "The calls of the protocol are not failing too often.";

	internal const string FAILING = "Too many calls of the protocol failed within the window.";

	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!NetTillerHealthResult.TryGetOptions(options, Options.DefaultName, context, out NetTillerHealthOptions? settings, out HealthCheckResult invalid))
		{
			return Task.FromResult(invalid);
		}

		// A protocol that nothing has gone to yet has no counts.
		ProtocolHealth health = source.Read(settings.Window).ByProtocol.TryGetValue(protocol, out ProtocolHealth? counted)
			? counted
			: new ProtocolHealth(protocol, ActiveEndpoints: 0, ActiveStreams: 0, Operations: 0, Failures: 0, ConnectFailures: 0, LastSuccess: null, LastFailure: null);

		// Percentages are compared without division: failed / calls >= percent / 100.
		bool failing = health.CallsWithin >= settings.ProtocolMinimumCalls && health.FailedCallsWithin * 100 >= settings.ProtocolFailureUnhealthyPercent * health.CallsWithin;
		Dictionary<string, object> data = new()
		{
			["activeEndpoints"] = (long)health.ActiveEndpoints,
			["operations"] = health.Operations,
			["failures"] = health.Failures,
			["connectFailures"] = health.ConnectFailures,
			["windowCalls"] = health.CallsWithin,
			["windowFailedCalls"] = health.FailedCallsWithin,
		};
		return Task.FromResult(NetTillerHealthResult.Of(context, failing ? HealthStatus.Unhealthy : HealthStatus.Healthy, failing ? FAILING : HEALTHY, data));
	}
}
