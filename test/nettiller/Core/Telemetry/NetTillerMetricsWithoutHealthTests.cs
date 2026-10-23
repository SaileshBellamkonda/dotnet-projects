// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="NetTillerMetrics"/> without health counters: every record still reaches its instrument, and the records that only the health counters read add no measurement.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerMetricsWithoutHealthTests
{
	/// <summary>
	/// Verifies that each recording member adds one measurement to the instrument of its own name.
	/// </summary>
	[Fact]
	public void Records_WithoutHealthCounters_ReachTheInstruments()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		using MeterObservation observation = MeterObservation.Of(factory);
		NetTillerMetrics metrics = new(factory);

		// Act
		metrics.ConnectStarted("linux");
		metrics.ConnectFinished("linux", "connect", TimeSpan.FromMilliseconds(5));
		metrics.ConnectRetried("linux", "connect");
		metrics.CommandStarted("linux");
		metrics.CommandFinished("linux", "error", TimeSpan.FromMilliseconds(7));
		metrics.SessionDisposeAbandoned("linux");
		metrics.SessionOpened("linux");
		metrics.SessionClosed("linux");
		metrics.PoolHit("linux");
		metrics.PoolMiss("linux");
		metrics.PoolEvicted("linux");
		metrics.PoolDiscarded("linux");

		// Assert: a failed connect and a failed command also count as a failure, and the closed session takes the opened one back.
		Assert.Single(observation.Of("nettiller.session.connect.attempts"));
		Assert.Single(observation.Of("nettiller.session.connect.failures"));
		Assert.Single(observation.Of("nettiller.command.runs"));
		Assert.Single(observation.Of("nettiller.command.failures"));
		Assert.Single(observation.Of("nettiller.session.dispose.abandoned"));
		Assert.Equal(14, observation.Measurements.Count);
		Assert.All(observation.Measurements, static measurement => Assert.Equal("linux", measurement.Tags[NetTillerTelemetryNames.TAG_DEVICE_TYPE]));
	}

	/// <summary>
	/// Verifies that the members that only feed the health counters record no measurement when there are none.
	/// </summary>
	[Fact]
	public void HealthOnlyRecords_WithoutHealthCounters_AddNoMeasurement()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		using MeterObservation observation = MeterObservation.Of(factory);
		NetTillerMetrics metrics = new(factory);

		// Act
		metrics.PoolHealthCheckFailed();
		metrics.PoolIdleChanged(1);
		metrics.PoolInUseChanged(1);

		// Assert
		Assert.Empty(observation.Measurements);
	}
}
