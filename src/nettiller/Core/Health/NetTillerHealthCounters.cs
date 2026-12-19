// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the per-protocol health is experimental; NetTiller.Core implements it

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// The counters behind <see cref="NetTillerHealth"/>: lock-free totals and the bounded map of the last success per credential domain.
/// </summary>
/// <remarks>
/// <para>
/// The totals are updated with interlocked operations on the hot path. The map has a fixed limit of domains and takes a lock only to note a success or a failure, which is once per operation and never on a read of the totals.
/// The events that a health check judges by how recent they are (a close that was abandoned, a pooled session that did not answer, a lease that was lost) are also kept in a <see cref="RollingEventCounter"/>, so that
/// a check asks "how many in the last five minutes" and not "how many since the start".
/// </para>
/// </remarks>
/// <param name="timeProvider">The clock that stamps a success.</param>
internal sealed class NetTillerHealthCounters(TimeProvider timeProvider)
{
	/// <summary>The most named credential domains the map holds, besides <see cref="DEFAULT_DOMAIN"/> and <see cref="OTHER_DOMAIN"/>.</summary>
	internal const int MAX_DOMAINS = 32;

	/// <summary>The name that stands for the default (unkeyed) credential domain.</summary>
	internal const string DEFAULT_DOMAIN = "default";

	/// <summary>The name that collects domains beyond the limit and names of another shape.</summary>
	internal const string OTHER_DOMAIN = "other";

	private const int MAX_DOMAIN_LENGTH = 64;

	private readonly Lock _gate = new();

	private readonly Dictionary<string, DomainTimes> _domains = new(StringComparer.Ordinal);

	private readonly RollingEventCounter _abandonedWindow = new(timeProvider);

	private readonly RollingEventCounter _poolHitWindow = new(timeProvider);

	private readonly RollingEventCounter _poolFailureWindow = new(timeProvider);

	private long _connectAttempts;

	private long _connectFailures;

	private long _commandRuns;

	private long _commandFailures;

	private long _activeSessions;

	private long _abandonedCloses;

	private long _connectRetries;

	private long _poolIdle;

	private long _poolInUse;

	private long _poolHits;

	private long _poolMisses;

	private long _poolEvictions;

	private long _poolDiscards;

	private long _poolHealthCheckFailures;

	private long _endpointPoolIdle;

	private long _endpointPoolInUse;

	private long _endpointPoolHits;

	private long _endpointPoolMisses;

	private long _endpointPoolEvictions;

	private long _endpointPoolDiscards;

	private long _lastSuccessTicks;

	private int _namedDomains;

	/// <summary>Counts a connection attempt.</summary>
	internal void ConnectStarted() => Interlocked.Increment(ref _connectAttempts);

	/// <summary>Counts a failed connection attempt.</summary>
	internal void ConnectFailed() => Interlocked.Increment(ref _connectFailures);

	/// <summary>Counts an operation on an open session.</summary>
	internal void CommandStarted() => Interlocked.Increment(ref _commandRuns);

	/// <summary>Counts a failed operation.</summary>
	internal void CommandFailed() => Interlocked.Increment(ref _commandFailures);

	/// <summary>Counts a session that opened.</summary>
	internal void SessionOpened() => Interlocked.Increment(ref _activeSessions);

	/// <summary>Counts a session that closed.</summary>
	internal void SessionClosed() => Interlocked.Decrement(ref _activeSessions);

	/// <summary>Counts a close that was abandoned.</summary>
	internal void CloseAbandoned()
	{
		_ = Interlocked.Increment(ref _abandonedCloses);
		_abandonedWindow.Add();
	}

	/// <summary>Counts a connect attempt that was repeated after a transient failure.</summary>
	internal void ConnectRetried() => Interlocked.Increment(ref _connectRetries);

	/// <summary>Counts a call that took a session from the session pool.</summary>
	internal void PoolHit()
	{
		_ = Interlocked.Increment(ref _poolHits);
		_poolHitWindow.Add();
	}

	/// <summary>Counts a call that found no usable pooled session.</summary>
	internal void PoolMiss() => Interlocked.Increment(ref _poolMisses);

	/// <summary>Counts an idle pooled session that the pool closed on its own.</summary>
	internal void PoolEvicted() => Interlocked.Increment(ref _poolEvictions);

	/// <summary>Counts a session that a call gave back and the pool closed instead of keeping.</summary>
	internal void PoolDiscarded() => Interlocked.Increment(ref _poolDiscards);

	/// <summary>Counts a pooled session that did not answer the health check of a reuse.</summary>
	internal void PoolHealthCheckFailed()
	{
		_ = Interlocked.Increment(ref _poolHealthCheckFailures);
		_poolFailureWindow.Add();
	}

	/// <summary>Notes that the number of idle pooled sessions changed.</summary>
	/// <param name="delta">Plus one when a session was pooled, minus one when it left the pool.</param>
	internal void PoolIdleChanged(int delta) => Interlocked.Add(ref _poolIdle, delta);

	/// <summary>Notes that the number of pooled sessions that a call holds changed.</summary>
	/// <param name="delta">Plus one when a call got a session, minus one when it gave it back.</param>
	internal void PoolInUseChanged(int delta) => Interlocked.Add(ref _poolInUse, delta);

	/// <summary>Counts a request that was served a pooled endpoint connection.</summary>
	internal void EndpointPoolHit() => Interlocked.Increment(ref _endpointPoolHits);

	/// <summary>Counts a request that asked for reuse and opened a new endpoint connection.</summary>
	internal void EndpointPoolMiss() => Interlocked.Increment(ref _endpointPoolMisses);

	/// <summary>Counts an idle endpoint connection that the pool closed.</summary>
	internal void EndpointPoolEvicted() => Interlocked.Increment(ref _endpointPoolEvictions);

	/// <summary>Counts an endpoint connection that a caller gave back and the pool did not keep.</summary>
	internal void EndpointPoolDiscarded() => Interlocked.Increment(ref _endpointPoolDiscards);

	/// <summary>Moves the number of idle endpoint connections.</summary>
	/// <param name="delta">The change.</param>
	internal void EndpointPoolIdleChanged(int delta) => Interlocked.Add(ref _endpointPoolIdle, delta);

	/// <summary>Moves the number of pooled endpoint connections that callers hold.</summary>
	/// <param name="delta">The change.</param>
	internal void EndpointPoolInUseChanged(int delta) => Interlocked.Add(ref _endpointPoolInUse, delta);

	/// <summary>Gets the counts of the endpoint pool. An endpoint connection has no health check of its own, so that count is zero.</summary>
	/// <returns>The counts.</returns>
	internal NetTillerPoolCounts EndpointPoolCounts() => new(
		Interlocked.Read(ref _endpointPoolIdle),
		Interlocked.Read(ref _endpointPoolInUse),
		Interlocked.Read(ref _endpointPoolHits),
		Interlocked.Read(ref _endpointPoolMisses),
		Interlocked.Read(ref _endpointPoolEvictions),
		Interlocked.Read(ref _endpointPoolDiscards),
		HealthCheckFailures: 0);

	/// <summary>Gets the counters of the device slots, which the lease observer feeds.</summary>
	/// <value>The counters; one set for the whole process.</value>
	internal NetTillerLeaseCounters Leases { get; } = new(timeProvider);

	/// <summary>Gets the counts of the endpoint protocols.</summary>
	internal NetTillerProtocolCounters Protocols { get; } = new(timeProvider);

	/// <summary>Gets the time the counters were created, which is when the telemetry of this process started.</summary>
	/// <value>A UTC time; the point a credential domain that never succeeded is measured from.</value>
	internal DateTimeOffset StartedAt { get; } = timeProvider.GetUtcNow();

	/// <summary>Gets the number of connect attempts that were repeated after a transient failure.</summary>
	/// <value>A total since the start of the process.</value>
	internal long ConnectRetries => Interlocked.Read(ref _connectRetries);

	/// <summary>Reads the counters of the session pool.</summary>
	/// <returns>The counts at this moment; each is read on its own, so a count can be one operation ahead of another.</returns>
	/// <remarks>The public snapshot carries these counts as <see cref="NetTillerHealthSnapshot.Pool"/>, which is what the pool health check reads.</remarks>
	internal NetTillerPoolCounts PoolCounts() => new(
		Interlocked.Read(ref _poolIdle),
		Interlocked.Read(ref _poolInUse),
		Interlocked.Read(ref _poolHits),
		Interlocked.Read(ref _poolMisses),
		Interlocked.Read(ref _poolEvictions),
		Interlocked.Read(ref _poolDiscards),
		Interlocked.Read(ref _poolHealthCheckFailures));

	/// <summary>Counts the abandoned closes of a recent window.</summary>
	/// <param name="window">How far back to look; see <see cref="RollingEventCounter.Sum"/>.</param>
	/// <returns>The number of closes that were abandoned within the window.</returns>
	internal long AbandonedClosesWithin(TimeSpan window) => _abandonedWindow.Sum(window);

	/// <summary>Counts the reuses of pooled sessions of a recent window.</summary>
	/// <param name="window">How far back to look; see <see cref="RollingEventCounter.Sum"/>.</param>
	/// <returns>The reuses that worked (<c>Hits</c>) and those where the pooled session did not answer the health check (<c>Failures</c>) within the window.</returns>
	internal (long Hits, long Failures) PoolReusesWithin(TimeSpan window) => (_poolHitWindow.Sum(window), _poolFailureWindow.Sum(window));

	/// <summary>Notes a success now.</summary>
	/// <param name="domain">The credential domain (the service key), or <see langword="null"/> for the default domain.</param>
	internal void NoteSuccess(string? domain)
	{
		long ticks = timeProvider.GetUtcNow().UtcTicks;
		long seen = Volatile.Read(ref _lastSuccessTicks);
		while (ticks > seen)
		{
			long previous = Interlocked.CompareExchange(ref _lastSuccessTicks, ticks, seen);
			if (previous == seen)
			{
				break;
			}

			seen = previous;
		}

		lock (_gate)
		{
			DomainTimes times = TimesOf(BoundDomain(domain));
			times.Success = Math.Max(times.Success, ticks);
		}
	}

	/// <summary>Notes a failure now, unless the outcome says nothing about whether the domain can reach and operate its devices.</summary>
	/// <param name="domain">The credential domain (the service key), or <see langword="null"/> for the default domain.</param>
	/// <param name="outcome">The outcome of the operation, one of the outcomes of <see cref="NetTillerTelemetryNames"/>.</param>
	/// <remarks>A cancellation is the caller's decision, a busy device is the lease limit working as designed (the lease check reports it), and an unsupported request is the caller's mistake; none of them is a sign that the domain is failing.</remarks>
	internal void NoteFailure(string? domain, string outcome)
	{
		if (!CountsAgainstHealth(outcome))
		{
			return;
		}

		long ticks = timeProvider.GetUtcNow().UtcTicks;
		lock (_gate)
		{
			DomainTimes times = TimesOf(BoundDomain(domain));
			times.Failure = Math.Max(times.Failure, ticks);
		}
	}

	/// <summary>Says whether a failure with an outcome is a sign that something is not working, see <see cref="NoteFailure"/>.</summary>
	/// <param name="outcome">One of the outcomes of <see cref="NetTillerTelemetryNames"/>.</param>
	/// <returns><see langword="false"/> for a cancellation, a busy device and an unsupported request.</returns>
	internal static bool CountsAgainstHealth(string outcome) =>
		outcome is not (NetTillerTelemetryNames.OUTCOME_CANCELED or NetTillerTelemetryNames.OUTCOME_BUSY or NetTillerTelemetryNames.OUTCOME_UNSUPPORTED);

	/// <summary>Reads when a credential domain last succeeded and last failed.</summary>
	/// <param name="domain">The credential domain (the service key), or <see langword="null"/> for the default domain.</param>
	/// <returns>The UTC ticks of the last success and of the last failure; zero for one that has not happened. A domain beyond the limit is read under <c>other</c>, where it was noted.</returns>
	internal (long Success, long Failure) DomainActivity(string? domain)
	{
		string name = BoundDomain(domain);
		lock (_gate)
		{
			bool reserved = name is DEFAULT_DOMAIN or OTHER_DOMAIN;
			if (!_domains.ContainsKey(name) && !reserved && _namedDomains >= MAX_DOMAINS)
			{
				name = OTHER_DOMAIN;
			}

			return _domains.TryGetValue(name, out DomainTimes? times) ? (times.Success, times.Failure) : (0, 0);
		}
	}

	/// <summary>Takes a snapshot whose members that count within a window cover the longest window the counters keep.</summary>
	/// <param name="now">The time of the snapshot.</param>
	/// <returns>The snapshot.</returns>
	internal NetTillerHealthSnapshot Snapshot(DateTimeOffset now) => Snapshot(now, RollingEventCounter.MaxWindow);

	/// <summary>Takes a snapshot.</summary>
	/// <param name="now">The time of the snapshot.</param>
	/// <param name="window">How far back the members that count within a window look; see <see cref="RollingEventCounter.Sum"/>.</param>
	/// <returns>The snapshot.</returns>
	internal NetTillerHealthSnapshot Snapshot(DateTimeOffset now, TimeSpan window)
	{
		Dictionary<string, DateTimeOffset> successes;
		Dictionary<string, DateTimeOffset> failures;
		lock (_gate)
		{
			successes = new Dictionary<string, DateTimeOffset>(_domains.Count, StringComparer.Ordinal);
			failures = new Dictionary<string, DateTimeOffset>(_domains.Count, StringComparer.Ordinal);
			foreach (KeyValuePair<string, DomainTimes> entry in _domains)
			{
				if (entry.Value.Success != 0)
				{
					successes[entry.Key] = new DateTimeOffset(entry.Value.Success, TimeSpan.Zero);
				}

				if (entry.Value.Failure != 0)
				{
					failures[entry.Key] = new DateTimeOffset(entry.Value.Failure, TimeSpan.Zero);
				}
			}
		}

		(long hits, long failedReuses) = PoolReusesWithin(window);

		long last = Volatile.Read(ref _lastSuccessTicks);
		return new NetTillerHealthSnapshot
		{
			CapturedAt = now,
			ActiveSessions = Interlocked.Read(ref _activeSessions),
			ConnectAttempts = Interlocked.Read(ref _connectAttempts),
			ConnectFailures = Interlocked.Read(ref _connectFailures),
			CommandRuns = Interlocked.Read(ref _commandRuns),
			CommandFailures = Interlocked.Read(ref _commandFailures),
			AbandonedCloses = Interlocked.Read(ref _abandonedCloses),
			LastSuccessAt = last == 0 ? null : new DateTimeOffset(last, TimeSpan.Zero),
			LastSuccessByDomain = successes.ToFrozenDictionary(StringComparer.Ordinal),
			LastFailureByDomain = failures.ToFrozenDictionary(StringComparer.Ordinal),
			StartedAt = StartedAt,
			Pool = PoolCounts(),
			Leases = Leases.Read(window),
			AbandonedClosesWithin = AbandonedClosesWithin(window),
			PoolHitsWithin = hits,
			PoolFailuresWithin = failedReuses,
			ByProtocol = Protocols.Snapshot(window),
		};
	}

	/// <summary>Finds the entry of a bounded domain name, adding it within the limit of named domains; a named domain beyond the limit is entered under <see cref="OTHER_DOMAIN"/>. The caller holds the lock.</summary>
	private DomainTimes TimesOf(string name)
	{
		bool reserved = name is DEFAULT_DOMAIN or OTHER_DOMAIN;
		if (!reserved && !_domains.ContainsKey(name))
		{
			if (_namedDomains >= MAX_DOMAINS)
			{
				name = OTHER_DOMAIN;
			}
			else
			{
				_namedDomains++;
			}
		}

		if (!_domains.TryGetValue(name, out DomainTimes? times))
		{
			times = new DomainTimes();
			_domains.Add(name, times);
		}

		return times;
	}

	/// <summary>Bounds a credential domain name.</summary>
	/// <param name="domain">The service key, or <see langword="null"/> or blank for the default domain.</param>
	/// <returns><see cref="DEFAULT_DOMAIN"/> for none; the name when it has at most 64 characters of letters, digits and <c>_</c>, <c>-</c>, <c>.</c>, <c>:</c>; otherwise <see cref="OTHER_DOMAIN"/>.</returns>
	internal static string BoundDomain(string? domain)
	{
		if (string.IsNullOrWhiteSpace(domain))
		{
			return DEFAULT_DOMAIN;
		}

		if (domain.Length > MAX_DOMAIN_LENGTH)
		{
			return OTHER_DOMAIN;
		}

		foreach (char c in domain)
		{
			if (!(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' or ':'))
			{
				return OTHER_DOMAIN;
			}
		}

		return domain;
	}

	private sealed class DomainTimes
	{
		public long Success { get; set; }

		public long Failure { get; set; }
	}
}
