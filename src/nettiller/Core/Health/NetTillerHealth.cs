// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Reads the health of NetTiller in this process as a <see cref="NetTillerHealthSnapshot"/>, without any dependency on a host or on ASP.NET Core.
/// </summary>
/// <remarks>
/// <para>
/// The counters behind a snapshot are the ones the telemetry already keeps (<see cref="NetTillerTelemetry"/>): the operation scope and the instruments update them, so recording a metric and updating the health are one
/// step and cannot disagree. <see cref="CoreNetTillerServiceCollectionExtensions"/> registers one instance per service provider. A host that wants health checks, with readiness and liveness, adds the
/// checks of the health package, which judge the snapshot that <see cref="GetSnapshot(TimeSpan)"/> takes; a host that wants its own format reads the snapshot itself.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NetTillerHealth
{
	/// <summary>The most named credential domains a snapshot lists, besides <c>default</c> and <c>other</c>; further domains count under <c>other</c>.</summary>
	public const int MAX_CREDENTIAL_DOMAINS = NetTillerHealthCounters.MAX_DOMAINS;

	private readonly NetTillerHealthCounters _counters;

	private readonly TimeProvider _timeProvider;

	/// <summary>Initializes a new instance of the <see cref="NetTillerHealth"/> class.</summary>
	/// <param name="counters">The counters the telemetry updates.</param>
	/// <param name="timeProvider">The clock of the snapshots.</param>
	internal NetTillerHealth(NetTillerHealthCounters counters, TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(counters);
		ArgumentNullException.ThrowIfNull(timeProvider);

		_counters = counters;
		_timeProvider = timeProvider;
	}

	/// <summary>Takes a snapshot of the counters; the members that count within a window cover the longest window the counters keep, one hour.</summary>
	/// <returns>The snapshot; it is a copy, so it does not change afterwards.</returns>
	public NetTillerHealthSnapshot GetSnapshot() => _counters.Snapshot(_timeProvider.GetUtcNow(), RollingEventCounter.MaxWindow);

	/// <summary>Takes a snapshot of the counters, with the events of a recent window counted for the members that count within a window.</summary>
	/// <param name="window">How far back to look: the counters keep one hour in steps of ten seconds, so a window is read as a whole number of those steps, a window shorter than ten seconds as ten seconds and a window beyond one hour as one hour.</param>
	/// <returns>The snapshot; it is a copy, so it does not change afterwards.</returns>
	public NetTillerHealthSnapshot GetSnapshot(TimeSpan window) => _counters.Snapshot(_timeProvider.GetUtcNow(), window);

	/// <summary>Names the credential domain that a service key is counted under.</summary>
	/// <param name="domain">The service key a client was registered under, or <see langword="null"/> or blank for the default registration.</param>
	/// <returns><c>default</c> for none; the key itself when it has at most 64 characters of ASCII letters, digits and
	/// <c>_</c>, <c>-</c>, <c>.</c>, <c>:</c>; otherwise <c>other</c>. The keys of
	/// <see cref="NetTillerHealthSnapshot.LastSuccessByDomain"/> and
	/// <see cref="NetTillerHealthSnapshot.LastFailureByDomain"/> are names of this kind.</returns>
	/// <remarks>A key that is a plain name can still be counted under <c>other</c> when more than <see cref="MAX_CREDENTIAL_DOMAINS"/> domains were named before it.</remarks>
	public static string BoundDomain(string? domain) => NetTillerHealthCounters.BoundDomain(domain);
}
