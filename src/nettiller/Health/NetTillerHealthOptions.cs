// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The thresholds of the health checks that <see cref="NetTillerHealthChecksBuilderExtensions.AddHealthChecks"/> registers.
/// </summary>
/// <remarks>
/// <para>
/// Every check grades what it sees as <see cref="Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Healthy"/>, <see cref="Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded"/> or unhealthy
/// (the failure status of its registration) by these values. A check grades by what happened, so a process that has done nothing is healthy and an idle one does not age into a problem. The defaults suit a service that runs
/// devices all day; a batch that runs once a night wants a longer <see cref="Window"/> and <see cref="DomainDegradedAfter"/>.
/// </para>
/// <para>
/// <b>Which options.</b> The shared checks (<c>nettiller-engine</c>, <c>nettiller-pool</c>, <c>nettiller-leases</c> and <c>nettiller-closes</c>) read the options without a name, because the counters behind them are those of
/// the whole process; configure them with <c>AddHealthChecks</c> on the default registration or with <c>services.Configure&lt;NetTillerHealthOptions&gt;</c>. The check of a credential domain reads
/// the options named by the service key of its registration, and uses <see cref="Window"/>, <see cref="DomainDegradedAfter"/> and <see cref="DomainUnhealthyAfter"/> of them. Invalid options are
/// reported by the check as a failure with a fixed description; the values are never part of a result.
/// </para>
/// </remarks>
public sealed class NetTillerHealthOptions
{
	/// <summary>The shortest value of <see cref="Window"/>: one bucket of the counters that keep the recent events, which are ten seconds long.</summary>
	internal static readonly TimeSpan MinWindow = TimeSpan.FromSeconds(10);

	/// <summary>The longest value of <see cref="Window"/>: the history the counters keep, one hour. A snapshot reads a longer window as this one, so a longer value would only be a promise the counters cannot keep.</summary>
	internal static readonly TimeSpan MaxWindow = TimeSpan.FromHours(1);

	/// <summary>Gets or sets how far back the checks look for abandoned closes, pooled sessions that did not answer, busy rejections, lost leases and a failing credential domain.</summary>
	/// <value>From 10 seconds to 1 hour; 5 minutes by default. The window is counted in buckets of 10 seconds and includes the bucket that is running, so it is exact to within 10 seconds.</value>
	public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets how long callers may wait for a device slot while no slot is granted or released anywhere before the engine is reported unhealthy (the <c>nettiller-engine</c> check, which liveness probes use).</summary>
	/// <value>From 1 minute to 24 hours; 1 hour by default. It is long on purpose: a file transfer of 30 minutes, which holds a slot while other callers wait, is not a stuck gate.</value>
	public TimeSpan GateStallAfter { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets or sets the number of sessions held from the session pool at which the engine is reported unhealthy.</summary>
	/// <value>At least 1, or <see langword="null"/> (the default) to leave the number unjudged. The pool limits only its idle sessions, so a session that is taken and never given back shows here before it exhausts the slots of the devices.</value>
	public int? SessionsInUseLimit { get; set; }

	/// <summary>Gets or sets how many reuses of pooled sessions the window needs before the share of failed reuses is judged.</summary>
	/// <value>At least 1; 10 by default. A reuse is a pooled session that a call took, passing or failing the health check.</value>
	public int PoolMinimumReuses { get; set; } = 10;

	/// <summary>Gets or sets the share of reuses, in percent, at which the pool is reported degraded.</summary>
	/// <value>From 1 to 100; 25 by default. The share is the pooled sessions that did not answer the health check of a reuse, of all reuses within the window.</value>
	public int PoolFailureDegradedPercent { get; set; } = 25;

	/// <summary>Gets or sets the share of reuses, in percent, at which the pool is reported unhealthy.</summary>
	/// <value>From <see cref="PoolFailureDegradedPercent"/> to 100; 75 by default.</value>
	public int PoolFailureUnhealthyPercent { get; set; } = 75;

	/// <summary>Gets or sets the number of callers waiting for a device slot at which the leases are reported degraded.</summary>
	/// <value>At least 1; 10 by default.</value>
	public int LeaseWaitersDegradedAt { get; set; } = 10;

	/// <summary>Gets or sets the number of acquisitions that failed with a busy device within the window at which the leases are reported degraded.</summary>
	/// <value>At least 1; 1 by default.</value>
	public int LeaseBusyDegradedAt { get; set; } = 1;

	/// <summary>Gets or sets the number of acquisitions that failed with a busy device within the window at which the leases are reported unhealthy.</summary>
	/// <value>At least <see cref="LeaseBusyDegradedAt"/>; 25 by default.</value>
	public int LeaseBusyUnhealthyAt { get; set; } = 25;

	/// <summary>Gets or sets the number of leases lost within the window at which the leases are reported degraded.</summary>
	/// <value>At least 1; 1 by default. Only a coordinator that shares leases between processes can lose one.</value>
	public int LeaseLostDegradedAt { get; set; } = 1;

	/// <summary>Gets or sets the number of leases lost within the window at which the leases are reported unhealthy.</summary>
	/// <value>At least <see cref="LeaseLostDegradedAt"/>; 3 by default.</value>
	public int LeaseLostUnhealthyAt { get; set; } = 3;

	/// <summary>Gets or sets the number of closes abandoned within the window at which the closes are reported degraded.</summary>
	/// <value>At least 1; 1 by default. A close is abandoned when the device does not finish it within <see cref="NetTillerOptions.SessionCloseTimeout"/>.</value>
	public int AbandonedClosesDegradedAt { get; set; } = 1;

	/// <summary>Gets or sets the number of closes abandoned within the window at which the closes are reported unhealthy.</summary>
	/// <value>At least <see cref="AbandonedClosesDegradedAt"/>; 10 by default.</value>
	public int AbandonedClosesUnhealthyAt { get; set; } = 10;

	/// <summary>Gets or sets how long a credential domain may go without a success, while it fails, before it is reported degraded.</summary>
	/// <value>From 1 second to 30 days; 5 minutes by default. It counts only while an operation of the domain failed within the <see cref="Window"/> after the last success, so an idle domain never ages into a problem. A domain that has never succeeded is measured from the start of the process.</value>
	public TimeSpan DomainDegradedAfter { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets how long a credential domain may go without a success, while it fails, before it is reported unhealthy.</summary>
	/// <value>From <see cref="DomainDegradedAfter"/> to 30 days; 15 minutes by default.</value>
	public TimeSpan DomainUnhealthyAfter { get; set; } = TimeSpan.FromMinutes(15);

	/// <summary>Gets or sets how many calls of an endpoint protocol the window needs before the share of failed calls is judged.</summary>
	/// <value>At least 1; 10 by default. A call is a typed operation, an open or a connection test of the operation runner.</value>
	public int ProtocolMinimumCalls { get; set; } = 10;

	/// <summary>Gets or sets the share of calls, in percent, at which an endpoint protocol is reported unhealthy.</summary>
	/// <value>From 1 to 100; 50 by default. The share is the calls of the protocol that failed, of all its calls within the window; a cancellation, a busy device and an unsupported request count in neither.</value>
	public int ProtocolFailureUnhealthyPercent { get; set; } = 50;
}
