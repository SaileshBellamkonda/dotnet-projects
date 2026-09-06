// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Feeds what the session pool does into the metrics, the counters behind the health, and the log.
/// </summary>
/// <remarks>
/// <para>
/// The metrics carry the bounded device type only: no host, no credential domain and no credential hash. The idle and in-use numbers and the health check failures are counters of the health only. Nothing here
/// fails the pool: whatever a meter or a logger throws is swallowed, because the pool calls these methods outside its locks and must go on.
/// </para>
/// </remarks>
/// <param name="telemetry">The telemetry the pool reports to.</param>
/// <param name="logger">The logger of the Debug lines, or <see langword="null"/>.</param>
internal sealed class SessionPoolTelemetry(NetTillerTelemetry telemetry, ILogger? logger) : ISessionPoolObserver
{
	/// <inheritdoc/>
	public void Hit(string deviceType) => Guard(() => telemetry.Metrics.PoolHit(deviceType));

	/// <inheritdoc/>
	public void Miss(string deviceType) => Guard(() => telemetry.Metrics.PoolMiss(deviceType));

	/// <inheritdoc/>
	public void Evicted(string deviceType, SessionPoolEviction reason) => Guard(() =>
	{
		telemetry.Metrics.PoolEvicted(deviceType);
		if (logger is not null)
		{
			NetTillerLog.PooledSessionEvicted(logger, NetTillerTagValues.DeviceType(deviceType), reason);
		}
	});

	/// <inheritdoc/>
	public void Discarded(string deviceType) => Guard(() =>
	{
		telemetry.Metrics.PoolDiscarded(deviceType);
		if (logger is not null)
		{
			NetTillerLog.PooledSessionDiscarded(logger, NetTillerTagValues.DeviceType(deviceType));
		}
	});

	/// <inheritdoc/>
	public void HealthCheckFailed(string deviceType) => Guard(telemetry.Metrics.PoolHealthCheckFailed);

	/// <inheritdoc/>
	public void SweepFailed(Exception exception) => Guard(() =>
	{
		if (logger is not null)
		{
			NetTillerLog.PooledSessionSweepFailed(logger, DeviceExceptionSanitizer.Describe(exception).ExceptionType);
		}
	});

	/// <inheritdoc/>
	public void IdleChanged(int delta) => Guard(() => telemetry.Metrics.PoolIdleChanged(delta));

	/// <inheritdoc/>
	public void InUseChanged(int delta) => Guard(() => telemetry.Metrics.PoolInUseChanged(delta));

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Telemetry must never fail the pool it observes.")]
	private static void Guard(Action report)
	{
		try
		{
			report();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
