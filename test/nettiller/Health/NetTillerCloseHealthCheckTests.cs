// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of <see cref="NetTillerCloseHealthCheck"/>: the states for the closes abandoned within the window, the recovery once the window has passed, and the data.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerCloseHealthCheckTests
{
	private static HealthCheckRig Rig(Action<NetTillerHealthOptions>? configure = null) => new(o =>
	{
		o.AbandonedClosesDegradedAt = 1;
		o.AbandonedClosesUnhealthyAt = 10;
		configure?.Invoke(o);
	});

	private static NetTillerCloseHealthCheck Check(HealthCheckRig rig) => new(rig.Source, rig.Options);

	/// <summary>
	/// Verifies that a process that abandoned nothing is healthy, with the data map of zeros.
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
		Assert.Equal(NetTillerCloseHealthCheck.HEALTHY, result.Description);
		Assert.Null(result.Exception);
		Assert.Equal(["abandonedCloses", "windowAbandonedCloses", "activeSessions"], result.Data.Keys);
		Assert.All(result.Data.Values, static value => Assert.Equal(0L, value));
	}

	/// <summary>
	/// Verifies the limits of the abandoned closes of the window: the first is degraded, the one before the unhealthy limit is degraded, and the unhealthy limit is unhealthy.
	/// </summary>
	/// <param name="abandoned">The closes abandoned in the window.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(0, HealthStatus.Healthy)]
	[InlineData(1, HealthStatus.Degraded)]
	[InlineData(9, HealthStatus.Degraded)]
	[InlineData(10, HealthStatus.Unhealthy)]
	public async Task CheckHealthAsync_GradesTheClosesAbandonedInTheWindow(int abandoned, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { AbandonedCloses = abandoned, AbandonedClosesWithin = abandoned };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(expected, result.Status);
		string description = expected switch
		{
			HealthStatus.Unhealthy => NetTillerCloseHealthCheck.FAILING,
			HealthStatus.Degraded => NetTillerCloseHealthCheck.DEGRADED,
			_ => NetTillerCloseHealthCheck.HEALTHY,
		};
		Assert.Equal(description, result.Description);
		Assert.Equal((long)abandoned, result.Data["windowAbandonedCloses"]);
		Assert.Equal((long)abandoned, result.Data["abandonedCloses"]);
	}

	/// <summary>
	/// Verifies that the check judges the closes of the window and not the total since the process started: an old abandoned close is in the total and no longer in the window, and the process is healthy.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_JudgesTheClosesOfTheWindowAndNotTheTotal()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { AbandonedCloses = 50, AbandonedClosesWithin = 0 };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(50L, result.Data["abandonedCloses"]);
		Assert.Equal(0L, result.Data["windowAbandonedCloses"]);
	}

	/// <summary>
	/// Verifies that the check asks the source for the window of its options, so that a longer window reaches further back and the default one is five minutes.
	/// </summary>
	/// <param name="minutes">The window of the options, or zero for the default.</param>
	/// <param name="expected">The window the source is asked for.</param>
	[Theory]
	[InlineData(0, 5)]
	[InlineData(30, 30)]
	[InlineData(60, 60)]
	public async Task CheckHealthAsync_AsksTheSourceForTheWindowOfTheOptions(int minutes, int expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig(o =>
		{
			if (minutes != 0)
			{
				o.Window = TimeSpan.FromMinutes(minutes);
			}
		});

		// Act
		_ = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal([TimeSpan.FromMinutes(expected)], rig.Source.Windows);
	}

	/// <summary>
	/// Verifies that the data reports the sessions that are open.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ReportsTheOpenSessions()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { ActiveSessions = 2 };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(2L, result.Data["activeSessions"]);
	}

	/// <summary>
	/// Verifies that the failure status of the registration decides what an unhealthy state is reported as.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ReportsAnUnhealthyStateAsTheFailureStatusOfTheRegistration()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Source.Snapshot = rig.Source.Snapshot with { AbandonedCloses = 10, AbandonedClosesWithin = 10 };

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig), HealthStatus.Degraded);

		// Assert
		Assert.Equal(HealthStatus.Degraded, result.Status);
		Assert.Equal(NetTillerCloseHealthCheck.FAILING, result.Description);
	}

	/// <summary>
	/// Verifies that options that are not valid are reported as a failure with a fixed description.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithInvalidOptions_ReportsAFailureWithAFixedDescription()
	{
		// Arrange
		using HealthCheckRig rig = Rig(static o => o.AbandonedClosesDegradedAt = 0);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
		Assert.Equal(NetTillerHealthResult.INVALID_OPTIONS, result.Description);
	}
}
