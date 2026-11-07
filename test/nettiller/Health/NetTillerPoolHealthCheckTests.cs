// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of <see cref="NetTillerPoolHealthCheck"/>: the share of pooled sessions that do not answer, the minimum number of reuses it needs, the window, and the data.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerPoolHealthCheckTests
{
	private static HealthCheckRig Rig(Action<NetTillerHealthOptions>? configure = null) => new(o =>
	{
		o.PoolMinimumReuses = 4;
		o.PoolFailureDegradedPercent = 25;
		o.PoolFailureUnhealthyPercent = 75;
		configure?.Invoke(o);
	});

	private static NetTillerPoolHealthCheck Check(HealthCheckRig rig) => new(rig.Source, rig.Options);

	private static void Reuses(HealthCheckRig rig, int worked, int failed) =>
		rig.Source.Snapshot = rig.Source.Snapshot with
		{
			Pool = rig.Source.Snapshot.Pool with { Hits = rig.Source.Snapshot.Pool.Hits + worked, HealthCheckFailures = rig.Source.Snapshot.Pool.HealthCheckFailures + failed },
			PoolHitsWithin = rig.Source.Snapshot.PoolHitsWithin + worked,
			PoolFailuresWithin = rig.Source.Snapshot.PoolFailuresWithin + failed,
		};

	/// <summary>
	/// Verifies that a pool that is off, or has not been used, is healthy, with a data map of zeros.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_OfAPoolThatWasNotUsed_IsHealthy()
	{
		// Arrange
		using HealthCheckRig rig = Rig();

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(NetTillerPoolHealthCheck.HEALTHY, result.Description);
		Assert.Null(result.Exception);
		Assert.Equal(["idle", "inUse", "hits", "misses", "evictions", "discards", "healthCheckFailures", "windowReuses", "windowReuseFailures"], result.Data.Keys);
		Assert.All(result.Data.Values, static value => Assert.Equal(0L, value));
	}

	/// <summary>
	/// Verifies the shares: 0 of 4 and one of 4 below the limit is healthy, 25 percent is degraded, 75 percent is unhealthy, and the limits themselves belong to the worse state.
	/// </summary>
	/// <param name="worked">The reuses that worked.</param>
	/// <param name="failed">The reuses where the pooled session did not answer.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(4, 0, HealthStatus.Healthy)]
	[InlineData(10, 1, HealthStatus.Healthy)]
	[InlineData(3, 1, HealthStatus.Degraded)]
	[InlineData(2, 2, HealthStatus.Degraded)]
	[InlineData(1, 3, HealthStatus.Unhealthy)]
	[InlineData(0, 4, HealthStatus.Unhealthy)]
	public async Task CheckHealthAsync_GradesTheShareOfFailedReuses(int worked, int failed, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		Reuses(rig, worked, failed);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(expected, result.Status);
		string description = expected switch
		{
			HealthStatus.Unhealthy => NetTillerPoolHealthCheck.FAILING,
			HealthStatus.Degraded => NetTillerPoolHealthCheck.DEGRADED,
			_ => NetTillerPoolHealthCheck.HEALTHY,
		};
		Assert.Equal(description, result.Description);
		Assert.Equal((long)(worked + failed), result.Data["windowReuses"]);
		Assert.Equal((long)failed, result.Data["windowReuseFailures"]);
	}

	/// <summary>
	/// Verifies that a share is not judged until the window holds the minimum number of reuses: three failures of three reuses are too few to say anything.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithFewerReusesThanTheMinimum_IsHealthy()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		Reuses(rig, 0, 3);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
	}

	/// <summary>
	/// Verifies that the check judges the reuses of the window and not the totals since the process started: failures that are in the total and no longer in the window do not make the pool unhealthy.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_JudgesTheReusesOfTheWindowAndNotTheTotals()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with
		{
			Pool = HealthNumbers.Pool(hits: 6, healthCheckFailures: 8),
			PoolHitsWithin = 6,
			PoolFailuresWithin = 0,
		};

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(8L, result.Data["healthCheckFailures"]);
		Assert.Equal(6L, result.Data["windowReuses"]);
		Assert.Equal(0L, result.Data["windowReuseFailures"]);
	}

	/// <summary>
	/// Verifies that the check counts the reuses that worked within the window and not the total of them since the process started: a thousand reuses in the total, none in the window and four failures in it make the pool unhealthy,
	/// with four reuses in the window.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_JudgesTheReusesThatWorkedInTheWindowAndNotTheirTotal()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with
		{
			Pool = HealthNumbers.Pool(hits: 1000, healthCheckFailures: 4),
			PoolHitsWithin = 0,
			PoolFailuresWithin = 4,
		};

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
		Assert.Equal(NetTillerPoolHealthCheck.FAILING, result.Description);
		Assert.Equal(1000L, result.Data["hits"]);
		Assert.Equal(4L, result.Data["windowReuses"]);
		Assert.Equal(4L, result.Data["windowReuseFailures"]);
	}

	/// <summary>
	/// Verifies that the check asks the source for the window of its options, so that a longer window reaches further back.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_AsksTheSourceForTheWindowOfTheOptions()
	{
		// Arrange
		using HealthCheckRig rig = Rig(static o => o.Window = TimeSpan.FromMinutes(30));

		// Act
		_ = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal([TimeSpan.FromMinutes(30)], rig.Source.Windows);
	}

	/// <summary>
	/// Verifies the data: the sessions that wait and are held, and the totals of the pool.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ReportsTheCountsOfThePool()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { Pool = HealthNumbers.Pool(idle: 3, inUse: 2, hits: 5, misses: 2, evictions: 1, discards: 3), PoolHitsWithin = 5 };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(3L, result.Data["idle"]);
		Assert.Equal(2L, result.Data["inUse"]);
		Assert.Equal(5L, result.Data["hits"]);
		Assert.Equal(2L, result.Data["misses"]);
		Assert.Equal(1L, result.Data["evictions"]);
		Assert.Equal(3L, result.Data["discards"]);
		Assert.Equal(0L, result.Data["healthCheckFailures"]);
	}

	/// <summary>
	/// Verifies that the failure status of the registration decides what an unhealthy pool is reported as, and that a degraded pool stays degraded.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ReportsAnUnhealthyPoolAsTheFailureStatusOfTheRegistration()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		Reuses(rig, 0, 4);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig), HealthStatus.Degraded);

		// Assert
		Assert.Equal(HealthStatus.Degraded, result.Status);
		Assert.Equal(NetTillerPoolHealthCheck.FAILING, result.Description);
	}

	/// <summary>
	/// Verifies that options that are not valid are reported as a failure with a fixed description.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithInvalidOptions_ReportsAFailureWithAFixedDescription()
	{
		// Arrange
		using HealthCheckRig rig = Rig(static o => o.PoolMinimumReuses = 0);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
		Assert.Equal(NetTillerHealthResult.INVALID_OPTIONS, result.Description);
	}
}
