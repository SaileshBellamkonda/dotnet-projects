// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// A bounded picture of what NetTiller has done in this process: how many sessions are open, how many connections and operations ran and failed, how many closes were abandoned, and when the last success was.
/// </summary>
/// <remarks>
/// <para>
/// The numbers count since the process started and only go up (except <see cref="ActiveSessions"/>), so a monitor derives rates from two snapshots. Each value is read atomically; the snapshot as a whole is not a
/// transaction, so a count and the failures within it can be one operation apart. Nothing in a snapshot depends on a device: it holds no host, no user, no command and no device text, and the
/// per-domain map is limited to <see cref="NetTillerHealth.MAX_CREDENTIAL_DOMAINS"/> named entries (and the two reserved ones, <c>default</c> and <c>other</c>).
/// </para>
/// <para>
/// A snapshot taken with a window (<see cref="NetTillerHealth.GetSnapshot(TimeSpan)"/>) also counts the events of that window, which a monitor that judges by how recent an event is reads instead of a total: the closes that were
/// abandoned, the pooled sessions that did or did not answer, the busy rejections and the lost leases. The counts of the session pool and of the device slots, the start of the process and the last failure of each credential domain
/// are the numbers the health checks of the health package grade; a host that builds its own checks reads them here.
/// </para>
/// </remarks>
public sealed record NetTillerHealthSnapshot
{
	/// <summary>Gets the time the snapshot was taken, from the <see cref="TimeProvider"/> of the service.</summary>
	/// <value>A UTC time.</value>
	public required DateTimeOffset CapturedAt { get; init; }

	/// <summary>Gets the number of device sessions that are open now.</summary>
	/// <value>Zero or more; it can read below zero for a moment when a close is recorded before its open is seen.</value>
	public required long ActiveSessions { get; init; }

	/// <summary>Gets the number of connection attempts since the process started.</summary>
	/// <value>A count.</value>
	public required long ConnectAttempts { get; init; }

	/// <summary>Gets the number of connection attempts that failed (including canceled ones) since the process started.</summary>
	/// <value>A count.</value>
	public required long ConnectFailures { get; init; }

	/// <summary>Gets the number of operations run on open sessions since the process started.</summary>
	/// <value>A count.</value>
	public required long CommandRuns { get; init; }

	/// <summary>Gets the number of operations that failed (including canceled ones) since the process started.</summary>
	/// <value>A count.</value>
	public required long CommandFailures { get; init; }

	/// <summary>Gets the number of session closes that were abandoned because they did not finish within the close timeout.</summary>
	/// <value>A count; a value that keeps growing means closes are hanging.</value>
	public required long AbandonedCloses { get; init; }

	/// <summary>Gets the time of the last successful connection or operation.</summary>
	/// <value>A UTC time, or <see langword="null"/> when nothing has succeeded yet.</value>
	public DateTimeOffset? LastSuccessAt { get; init; }

	/// <summary>Gets the time of the last success of each credential domain (the service key a client was registered under, or <c>default</c>).</summary>
	/// <value>At most <see cref="NetTillerHealth.MAX_CREDENTIAL_DOMAINS"/> named entries plus <c>default</c> and <c>other</c>, keyed by a domain name of at most 64 characters; domains beyond the limit, and names of another shape, count under <c>other</c>.</value>
	public required IReadOnlyDictionary<string, DateTimeOffset> LastSuccessByDomain { get; init; }

	/// <summary>Gets the time of the last failure of each credential domain, in the same keys as <see cref="LastSuccessByDomain"/>.</summary>
	/// <value>
	/// Only the domains that failed. A cancellation, a busy device and an unsupported request are not failures of the domain and are not listed. The key of a domain is the name that <see cref="NetTillerHealth.BoundDomain"/> returns for its
	/// service key. Empty when nothing has failed.
	/// </value>
	public IReadOnlyDictionary<string, DateTimeOffset> LastFailureByDomain { get; init; } = FrozenDictionary<string, DateTimeOffset>.Empty;

	/// <summary>Gets the time the counters were created, which is when the telemetry of this process started.</summary>
	/// <value>A UTC time; the point a credential domain that never succeeded is measured from.</value>
	public DateTimeOffset StartedAt { get; init; }

	/// <summary>Gets what the session pool has counted.</summary>
	/// <value>The counts at the time of the snapshot; all zero while the pool is off.</value>
	public NetTillerPoolCounts Pool { get; init; }

	/// <summary>Gets what the lease observer has counted for the device slots.</summary>
	/// <value>The counts at the time of the snapshot; the busy rejections and the lost leases of the window are those of the window the snapshot was taken with.</value>
	public NetTillerLeaseCounts Leases { get; init; }

	/// <summary>Gets the number of session closes that were abandoned within the window of the snapshot.</summary>
	/// <value>A count; <see cref="AbandonedCloses"/> is the total since the process started.</value>
	public long AbandonedClosesWithin { get; init; }

	/// <summary>Gets the number of calls that took a session from the session pool and whose session answered, within the window of the snapshot.</summary>
	/// <value>A count.</value>
	public long PoolHitsWithin { get; init; }

	/// <summary>Gets the number of pooled sessions that did not answer the health check of a reuse, within the window of the snapshot.</summary>
	/// <value>A count.</value>
	public long PoolFailuresWithin { get; init; }

	/// <summary>Gets what the operation runner has done with each endpoint protocol, keyed by the protocol key.</summary>
	/// <value>Empty while nothing has gone through the runner: the command-line calls are not listed, so the other members say the same with and without this one.</value>
	[Experimental("GBNP0003", Message = "The per-protocol health is experimental: no protocol package feeds it yet and it may change in a minor release.")]
	public IReadOnlyDictionary<string, ProtocolHealth> ByProtocol { get; init; } = FrozenDictionary<string, ProtocolHealth>.Empty;
}
