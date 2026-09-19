// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The readiness check of one credential domain: has the domain worked recently, or is it failing?
/// </summary>
/// <remarks>
/// <para>
/// A domain is the service key a client was registered under (the unkeyed registration is <c>default</c>). The check compares the time of the last success of the domain with the time of its last failure. It judges
/// only a domain that is failing now: an operation of the domain failed within <see cref="NetTillerHealthOptions.Window"/> and no success followed it. Then it grades the time since the last success (for a domain that
/// has never succeeded, the time since the process started) against <see cref="NetTillerHealthOptions.DomainDegradedAfter"/> and <see cref="NetTillerHealthOptions.DomainUnhealthyAfter"/>. A domain with no failure
/// after its last success is healthy however long ago that was, so an idle process, and a process that has not done anything yet, are ready. A cancelled, a busy and an unsupported operation are not failures of the domain.
/// </para>
/// <para>
/// The data holds counts and durations only: <c>lastSuccessAgeSeconds</c> and <c>lastFailureAgeSeconds</c> when they exist, and <c>failing</c>. The name of the domain is the name of the registration, never part
/// of the data.
/// </para>
/// </remarks>
/// <param name="source">The source of the snapshots, which are those of the telemetry of this process; the time of a snapshot is the clock of that telemetry.</param>
/// <param name="options">The options.</param>
/// <param name="optionsName">The name of the options of the domain: its service key, or the default name.</param>
/// <param name="domain">The credential domain: the service key, or <see langword="null"/> for the default domain.</param>
internal sealed class NetTillerDomainHealthCheck(IHealthSource source, IOptionsMonitor<NetTillerHealthOptions> options, string optionsName, string? domain) : IHealthCheck
{
	/// <summary>The description of a domain that is not failing.</summary>
	internal const string HEALTHY = "The credential domain is not failing.";

	/// <summary>The description of a domain that is failing without a recent success.</summary>
	internal const string DEGRADED = "The credential domain fails and has not succeeded for a while.";

	/// <summary>The description of a domain that is failing without a success for a long time.</summary>
	internal const string FAILING = "The credential domain fails and has not succeeded for a long time.";

	/// <summary>The name that the snapshot lists the default (unkeyed) credential domain under.</summary>
	private const string DEFAULT_DOMAIN = "default";

	/// <summary>The name that the snapshot lists the domains beyond the limit, and the names of another shape, under.</summary>
	private const string OTHER_DOMAIN = "other";

	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!NetTillerHealthResult.TryGetOptions(options, optionsName, context, out NetTillerHealthOptions? settings, out HealthCheckResult invalid))
		{
			return Task.FromResult(invalid);
		}

		NetTillerHealthSnapshot snapshot = source.Read(settings.Window);
		long now = snapshot.CapturedAt.UtcTicks;
		(long success, long failure) = ActivityOf(snapshot, domain);
		bool failing = failure != 0 && failure > success && now - failure <= settings.Window.Ticks;
		Dictionary<string, object> data = new() { ["failing"] = failing };
		if (success != 0)
		{
			data["lastSuccessAgeSeconds"] = AgeSeconds(now, success);
		}

		if (failure != 0)
		{
			data["lastFailureAgeSeconds"] = AgeSeconds(now, failure);
		}

		HealthStatus status = HealthStatus.Healthy;
		if (failing)
		{
			long since = success != 0 ? success : snapshot.StartedAt.UtcTicks;
			TimeSpan withoutSuccess = TimeSpan.FromTicks(Math.Max(0, now - since));
			status = withoutSuccess >= settings.DomainUnhealthyAfter
				? HealthStatus.Unhealthy
				: withoutSuccess >= settings.DomainDegradedAfter ? HealthStatus.Degraded : HealthStatus.Healthy;
		}

		string description = status switch
		{
			HealthStatus.Unhealthy => FAILING,
			HealthStatus.Degraded => DEGRADED,
			_ => HEALTHY,
		};
		return Task.FromResult(NetTillerHealthResult.Of(context, status, description, data));
	}

	/// <summary>Reads when a credential domain last succeeded and last failed.</summary>
	/// <param name="snapshot">The snapshot.</param>
	/// <param name="domain">The credential domain (the service key), or <see langword="null"/> for the default domain.</param>
	/// <returns>The UTC ticks of the last success and of the last failure; zero for one that has not happened. A domain that the counters did not name, because the limit of named domains was reached, is read under <c>other</c>, where its activity was noted.</returns>
	private static (long Success, long Failure) ActivityOf(NetTillerHealthSnapshot snapshot, string? domain)
	{
		string name = NetTillerHealth.BoundDomain(domain);
		bool noted = snapshot.LastSuccessByDomain.ContainsKey(name) || snapshot.LastFailureByDomain.ContainsKey(name);
		if (!noted && name is not (DEFAULT_DOMAIN or OTHER_DOMAIN) && NamedDomains(snapshot) >= NetTillerHealth.MAX_CREDENTIAL_DOMAINS)
		{
			name = OTHER_DOMAIN;
		}

		return (TicksOf(snapshot.LastSuccessByDomain, name), TicksOf(snapshot.LastFailureByDomain, name));
	}

	private static int NamedDomains(NetTillerHealthSnapshot snapshot) =>
		snapshot.LastSuccessByDomain.Keys.Concat(snapshot.LastFailureByDomain.Keys).Where(static name => name is not (DEFAULT_DOMAIN or OTHER_DOMAIN)).Distinct(StringComparer.Ordinal).Count();

	private static long TicksOf(IReadOnlyDictionary<string, DateTimeOffset> times, string name) => times.TryGetValue(name, out DateTimeOffset time) ? time.UtcTicks : 0;

	private static long AgeSeconds(long now, long then) => (long)TimeSpan.FromTicks(Math.Max(0, now - then)).TotalSeconds;
}
