// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of <see cref="NetTillerLeaseHealthCheck"/>: the states for the callers that wait, the acquisitions that gave up and the leases that were lost, the window, the precedence of the descriptions, and the data.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerLeaseHealthCheckTests
{
	private static HealthCheckRig Rig(Action<NetTillerHealthOptions>? configure = null) => new(o =>
	{
		o.LeaseWaitersDegradedAt = 10;
		o.LeaseBusyDegradedAt = 1;
		o.LeaseBusyUnhealthyAt = 25;
		o.LeaseLostDegradedAt = 1;
		o.LeaseLostUnhealthyAt = 3;
		configure?.Invoke(o);
	});

	private static NetTillerLeaseHealthCheck Check(HealthCheckRig rig) => new(rig.Source, rig.Options);

	/// <summary>
	/// Verifies that a process whose devices were never contended is healthy, with the full data map of zeros.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_OfAFreshProcess_IsHealthy()
	{
		// Arrange
		using HealthCheckRig rig = Rig();

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(NetTillerLeaseHealthCheck.HEALTHY, result.Description);
		Assert.Null(result.Exception);
		Assert.Equal(
			["devices", "devicesAtCapacity", "heldSlots", "capacitySlots", "waiters", "granted", "busyRejections", "lostLeases", "windowBusyRejections", "windowLostLeases"],
			result.Data.Keys);
		Assert.All(result.Data.Values, static value => Assert.Equal(0L, value));
	}

	/// <summary>
	/// Verifies that slots held up to the capacity of every device are no problem: with the default of one session per device, a working device is always full.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithDevicesAtCapacity_IsHealthy_AndReportsThem()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(devices: 2, devicesAtCapacity: 1, heldSlots: 2, capacitySlots: 3, granted: 2) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(2L, result.Data["devices"]);
		Assert.Equal(1L, result.Data["devicesAtCapacity"]);
		Assert.Equal(2L, result.Data["heldSlots"]);
		Assert.Equal(3L, result.Data["capacitySlots"]);
		Assert.Equal(2L, result.Data["granted"]);
	}

	/// <summary>
	/// Verifies the limit of the callers who wait: one below is healthy and the limit is degraded; waiting alone never makes the leases unhealthy.
	/// </summary>
	/// <param name="waiters">The callers who wait.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(9, HealthStatus.Healthy)]
	[InlineData(10, HealthStatus.Degraded)]
	[InlineData(500, HealthStatus.Degraded)]
	public async Task CheckHealthAsync_GradesTheCallersWhoWait(int waiters, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(waiters: waiters) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal(expected == HealthStatus.Degraded ? NetTillerLeaseHealthCheck.WAITING : NetTillerLeaseHealthCheck.HEALTHY, result.Description);
		Assert.Equal((long)waiters, result.Data["waiters"]);
	}

	/// <summary>
	/// Verifies the limits of the busy rejections of the window: none is healthy, the first is degraded, the limit before the unhealthy one is degraded, and the unhealthy limit is unhealthy.
	/// </summary>
	/// <param name="rejections">The acquisitions that gave up in the window.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(0, HealthStatus.Healthy)]
	[InlineData(1, HealthStatus.Degraded)]
	[InlineData(24, HealthStatus.Degraded)]
	[InlineData(25, HealthStatus.Unhealthy)]
	public async Task CheckHealthAsync_GradesTheBusyRejectionsOfTheWindow(int rejections, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(busyRejections: rejections, busyInWindow: rejections) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal(expected == HealthStatus.Healthy ? NetTillerLeaseHealthCheck.HEALTHY : NetTillerLeaseHealthCheck.BUSY, result.Description);
		Assert.Equal((long)rejections, result.Data["windowBusyRejections"]);
	}

	/// <summary>
	/// Verifies the limits of the leases lost in the window.
	/// </summary>
	/// <param name="lost">The leases lost in the window.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(0, HealthStatus.Healthy)]
	[InlineData(1, HealthStatus.Degraded)]
	[InlineData(2, HealthStatus.Degraded)]
	[InlineData(3, HealthStatus.Unhealthy)]
	public async Task CheckHealthAsync_GradesTheLostLeasesOfTheWindow(int lost, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(lostLeases: lost, lostInWindow: lost) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal(expected == HealthStatus.Healthy ? NetTillerLeaseHealthCheck.HEALTHY : NetTillerLeaseHealthCheck.LOST, result.Description);
		Assert.Equal((long)lost, result.Data["windowLostLeases"]);
	}

	/// <summary>
	/// Verifies that the check judges the busy rejections and the lost leases of the window and not the totals since the process started, and still reports the totals.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_JudgesTheEventsOfTheWindowAndNotTheTotals()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(busyRejections: 30, lostLeases: 1, busyInWindow: 0, lostInWindow: 0) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(30L, result.Data["busyRejections"]);
		Assert.Equal(1L, result.Data["lostLeases"]);
		Assert.Equal(0L, result.Data["windowBusyRejections"]);
		Assert.Equal(0L, result.Data["windowLostLeases"]);
	}

	/// <summary>
	/// Verifies that the check asks the source for the window of its options.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_AsksTheSourceForTheWindowOfTheOptions()
	{
		// Arrange
		using HealthCheckRig rig = Rig(static o => o.Window = TimeSpan.FromMinutes(45));

		// Act
		_ = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal([TimeSpan.FromMinutes(45)], rig.Source.Windows);
	}

	/// <summary>
	/// Verifies that when several causes are as bad, the description names a lost lease before a busy rejection before a waiting caller.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithSeveralCausesAsBad_NamesTheLostLeaseFirst()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(busyInWindow: 25, lostInWindow: 3) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
		Assert.Equal(NetTillerLeaseHealthCheck.LOST, result.Description);
	}

	/// <summary>
	/// Verifies that the worst state wins and that the description names the cause of that state: a degraded loss does not hide the busy rejections that make the leases unhealthy.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithADegradedLossAndUnhealthyRejections_NamesTheRejections()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(busyInWindow: 25, lostInWindow: 1) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
		Assert.Equal(NetTillerLeaseHealthCheck.BUSY, result.Description);
	}

	/// <summary>
	/// Verifies that a rejection and a waiting caller, both degraded, are described by the rejection, and that a waiting caller is described when nothing else is wrong.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithADegradedRejectionAndWaitingCallers_NamesTheRejection()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(waiters: 10, busyInWindow: 1) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Degraded, result.Status);
		Assert.Equal(NetTillerLeaseHealthCheck.BUSY, result.Description);
	}

	/// <summary>
	/// Verifies that the failure status of the registration decides what an unhealthy state is reported as.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ReportsAnUnhealthyStateAsTheFailureStatusOfTheRegistration()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(busyInWindow: 25) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig), HealthStatus.Degraded);

		// Assert
		Assert.Equal(HealthStatus.Degraded, result.Status);
	}

	/// <summary>
	/// Verifies that options that are not valid are reported as a failure with a fixed description.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithInvalidOptions_ReportsAFailureWithAFixedDescription()
	{
		// Arrange
		using HealthCheckRig rig = Rig(static o => o.LeaseBusyUnhealthyAt = 0);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
		Assert.Equal(NetTillerHealthResult.INVALID_OPTIONS, result.Description);
	}
}
