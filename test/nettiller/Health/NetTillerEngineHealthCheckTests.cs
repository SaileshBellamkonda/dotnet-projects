// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of <see cref="NetTillerEngineHealthCheck"/>, the liveness check: the states it reports, the thresholds that move it, and that an idle or fresh process is healthy.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerEngineHealthCheckTests
{
	private static readonly TimeSpan _stall = TimeSpan.FromMinutes(10);

	private static HealthCheckRig Rig(Action<NetTillerHealthOptions>? configure = null) => new(o =>
	{
		o.GateStallAfter = _stall;
		configure?.Invoke(o);
	});

	private static NetTillerEngineHealthCheck Check(HealthCheckRig rig) => new(rig.Source, rig.Options);

	/// <summary>
	/// Verifies that a process that has done nothing is live, with a data map of zeros.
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
		Assert.Equal(NetTillerEngineHealthCheck.HEALTHY, result.Description);
		Assert.Null(result.Exception);
		Assert.Equal(["waiters", "heldSlots", "stalledSeconds", "sessionsInUse"], result.Data.Keys);
		Assert.All(result.Data.Values, static value => Assert.Equal(0L, value));
	}

	/// <summary>
	/// Verifies that a process that has been idle for days, with nobody waiting, is live: age alone is never a reason to restart.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_OfAnIdleProcess_IsHealthy()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(granted: 1, sinceProgress: TimeSpan.FromDays(3)) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
	}

	/// <summary>
	/// Verifies the stall limit: a caller who waits is no problem until the limit has passed without a grant or a release, and the limit itself is the first unhealthy moment.
	/// </summary>
	/// <param name="seconds">The time the caller has waited without progress.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(0, HealthStatus.Healthy)]
	[InlineData(599, HealthStatus.Healthy)]
	[InlineData(600, HealthStatus.Unhealthy)]
	[InlineData(7200, HealthStatus.Unhealthy)]
	public async Task CheckHealthAsync_WhenACallerWaitsWithoutProgress_IsUnhealthyAtTheStallLimit(int seconds, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(devices: 1, devicesAtCapacity: 1, heldSlots: 1, capacitySlots: 1, waiters: 1, granted: 1, sinceProgress: TimeSpan.FromSeconds(seconds)) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal(expected == HealthStatus.Unhealthy ? NetTillerEngineHealthCheck.STALLED : NetTillerEngineHealthCheck.HEALTHY, result.Description);
		Assert.Equal(1L, result.Data["waiters"]);
		Assert.Equal(1L, result.Data["heldSlots"]);
		Assert.Equal((long)seconds, result.Data["stalledSeconds"]);
	}

	/// <summary>
	/// Verifies that a gate that moves is not stuck: a release after a long wait restarts the clock of the stall.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_AfterASlotIsReleased_IsHealthyAgain()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(devices: 1, devicesAtCapacity: 1, heldSlots: 1, capacitySlots: 1, waiters: 1, granted: 1, sinceProgress: TimeSpan.FromMinutes(30)) };
		HealthCheckResult stuck = await HealthCheckRig.Run(Check(rig));

		// Act
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(waiters: 1, granted: 1, sinceProgress: TimeSpan.Zero) };
		HealthCheckResult moving = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, stuck.Status);
		Assert.Equal(HealthStatus.Healthy, moving.Status);
	}

	/// <summary>
	/// Verifies that the sessions held from the pool are not judged unless a limit is set.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithManySessionsInUseAndNoLimit_IsHealthy()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Pool = HealthNumbers.Pool(inUse: 10_000) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(10_000L, result.Data["sessionsInUse"]);
	}

	/// <summary>
	/// Verifies the limit of the sessions held from the pool: one below is healthy, the limit itself is unhealthy.
	/// </summary>
	/// <param name="inUse">The sessions held from the pool.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(4, HealthStatus.Healthy)]
	[InlineData(5, HealthStatus.Unhealthy)]
	[InlineData(6, HealthStatus.Unhealthy)]
	public async Task CheckHealthAsync_WithALimitOfSessionsInUse_IsUnhealthyAtTheLimit(int inUse, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig(static o => o.SessionsInUseLimit = 5);
		rig.Source.Snapshot = rig.Source.Snapshot with { Pool = HealthNumbers.Pool(inUse: inUse) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal(expected == HealthStatus.Unhealthy ? NetTillerEngineHealthCheck.EXHAUSTED : NetTillerEngineHealthCheck.HEALTHY, result.Description);
	}

	/// <summary>
	/// Verifies that the failure status of the registration decides what an unhealthy engine is reported as, so a host can keep a probe from failing.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ReportsAnUnhealthyEngineAsTheFailureStatusOfTheRegistration()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Leases = HealthNumbers.Leases(waiters: 1, sinceProgress: _stall) };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig), HealthStatus.Degraded);

		// Assert
		Assert.Equal(HealthStatus.Degraded, result.Status);
		Assert.Equal(NetTillerEngineHealthCheck.STALLED, result.Description);
	}

	/// <summary>
	/// Verifies that the check asks the source for the window of its options.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_AsksTheSourceForTheWindowOfTheOptions()
	{
		// Arrange
		using HealthCheckRig rig = Rig(static o => o.Window = TimeSpan.FromMinutes(17));

		// Act
		_ = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal([TimeSpan.FromMinutes(17)], rig.Source.Windows);
	}

	/// <summary>
	/// Verifies that options that are not valid are reported as a failure with a fixed description, not as an exception, and with no value.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithInvalidOptions_ReportsAFailureWithAFixedDescription()
	{
		// Arrange
		using HealthCheckRig rig = Rig(static o => o.Window = TimeSpan.FromSeconds(4242));

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
		Assert.Equal(NetTillerHealthResult.INVALID_OPTIONS, result.Description);
		Assert.Null(result.Exception);
		Assert.Empty(result.Data);
	}

	/// <summary>
	/// Verifies that a check refuses to run without a context.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithoutAContext_Throws()
	{
		// Arrange
		using HealthCheckRig rig = Rig();

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await Check(rig).CheckHealthAsync(null!, TestContext.Current.CancellationToken));
	}
}
