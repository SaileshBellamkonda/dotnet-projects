// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The readiness check of the device slots: are the sessions to a device limited as designed, without callers giving up or leases getting lost?
/// </summary>
/// <remarks>
/// <para>
/// The check reads the leases at the one place they pass (the client counts them as it takes and gives back a slot), so it covers the default coordinator and one an application registered. It grades, worst first, the leases that
/// were lost within <see cref="NetTillerHealthOptions.Window"/> (<see cref="NetTillerHealthOptions.LeaseLostDegradedAt"/>, <see cref="NetTillerHealthOptions.LeaseLostUnhealthyAt"/>), the acquisitions that failed because the
/// device stayed busy (<see cref="NetTillerHealthOptions.LeaseBusyDegradedAt"/>, <see cref="NetTillerHealthOptions.LeaseBusyUnhealthyAt"/>), and the callers that wait now (<see cref="NetTillerHealthOptions.LeaseWaitersDegradedAt"/>).
/// The result takes the worst of the three, and its description names the cause of that state (a lost lease before a busy rejection before a waiting caller when several are as bad).
/// Held slots against capacity are reported but do not grade: a device with one session slot, the default, is full whenever it works.
/// </para>
/// <para>
/// The data holds counts only: <c>devices</c> with a slot held, how many are <c>devicesAtCapacity</c>, the <c>heldSlots</c> and the <c>capacitySlots</c> of those devices, the <c>waiters</c>, the totals <c>granted</c>,
/// <c>busyRejections</c> and <c>lostLeases</c>, and the busy rejections and lost leases of the window (<c>windowBusyRejections</c>, <c>windowLostLeases</c>). A device is never named.
/// </para>
/// </remarks>
/// <param name="source">The source of the snapshots, which are those of the telemetry of this process.</param>
/// <param name="options">The options; the check reads the ones without a name.</param>
internal sealed class NetTillerLeaseHealthCheck(IHealthSource source, IOptionsMonitor<NetTillerHealthOptions> options) : IHealthCheck
{
	/// <summary>The description when the slots are available.</summary>
	internal const string HEALTHY = "Device slots are granted and released as designed.";

	/// <summary>The description when leases were lost.</summary>
	internal const string LOST = "Leases were lost within the window.";

	/// <summary>The description when acquisitions failed because the device stayed busy.</summary>
	internal const string BUSY = "Callers gave up waiting for a busy device within the window.";

	/// <summary>The description when many callers wait.</summary>
	internal const string WAITING = "Many callers wait for a device slot.";

	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!NetTillerHealthResult.TryGetOptions(options, Options.DefaultName, context, out NetTillerHealthOptions? settings, out HealthCheckResult invalid))
		{
			return Task.FromResult(invalid);
		}

		NetTillerLeaseCounts leases = source.Read(settings.Window).Leases;
		HealthStatus lost = NetTillerHealthResult.Grade(leases.LostInWindow, settings.LeaseLostDegradedAt, settings.LeaseLostUnhealthyAt);
		HealthStatus busy = NetTillerHealthResult.Grade(leases.BusyInWindow, settings.LeaseBusyDegradedAt, settings.LeaseBusyUnhealthyAt);
		HealthStatus waiting = leases.Waiters >= settings.LeaseWaitersDegradedAt ? HealthStatus.Degraded : HealthStatus.Healthy;
		HealthStatus status = NetTillerHealthResult.Worse(NetTillerHealthResult.Worse(lost, busy), waiting);
		string description = status == HealthStatus.Healthy
			? HEALTHY
			: lost == status ? LOST : busy == status ? BUSY : WAITING;
		Dictionary<string, object> data = new()
		{
			["devices"] = (long)leases.Devices,
			["devicesAtCapacity"] = (long)leases.DevicesAtCapacity,
			["heldSlots"] = leases.HeldSlots,
			["capacitySlots"] = leases.CapacitySlots,
			["waiters"] = leases.Waiters,
			["granted"] = leases.Granted,
			["busyRejections"] = leases.BusyRejections,
			["lostLeases"] = leases.LostLeases,
			["windowBusyRejections"] = leases.BusyInWindow,
			["windowLostLeases"] = leases.LostInWindow,
		};
		return Task.FromResult(NetTillerHealthResult.Of(context, status, description, data));
	}
}
