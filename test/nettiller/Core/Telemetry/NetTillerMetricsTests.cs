// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="NetTillerMetrics"/> through a <see cref="MeterListener"/>: the instruments keep the names, units and tag keys they had, the meter is the one the telemetry names say, and no measurement carries a tag
/// outside the allow-list or a value outside its set.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerMetricsTests
{
	private static readonly string[] _keptInstrumentNames =
	[
		"nettiller.session.connect.attempts",
		"nettiller.session.connect.failures",
		"nettiller.session.connect.duration",
		"nettiller.command.runs",
		"nettiller.command.failures",
		"nettiller.command.duration",
		"nettiller.session.dispose.abandoned",
	];

	/// <summary>
	/// Verifies that the instruments published are exactly the ones of the catalogue, with the name, unit, description and type the catalogue says, and that the seven instruments that existed before keep their names.
	/// </summary>
	[Fact]
	public void Instruments_AreExactlyTheCatalogue_AndKeepTheirNames()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		using MeterObservation observation = MeterObservation.Of(factory);

		// Act
		_ = new NetTillerMetrics(factory);

		// Assert
		IReadOnlyList<ObservedInstrument> published = observation.Instruments;
		Assert.Equal(NetTillerTelemetryCatalog.Instruments.Count, published.Count);
		foreach (NetTillerInstrumentInfo expected in NetTillerTelemetryCatalog.Instruments)
		{
			ObservedInstrument actual = Assert.Single(published, instrument => instrument.Name == expected.Name);
			Assert.Equal(expected.Unit, actual.Unit);
			Assert.Equal(expected.Description, actual.Description);
			Assert.Equal(expected.Kind switch
			{
				NetTillerInstrumentKind.Counter => "Counter`1",
				NetTillerInstrumentKind.UpDownCounter => "UpDownCounter`1",
				_ => "Histogram`1",
			}, actual.Kind);
		}

		Assert.All(_keptInstrumentNames, name => Assert.Contains(published, instrument => instrument.Name == name));
	}

	/// <summary>
	/// Verifies that the meter the instruments live on carries the name and version of the telemetry names and the scope of the factory that created it.
	/// </summary>
	[Fact]
	public void Meter_WhenCreatedByAFactory_HasTheNameVersionAndScope()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();

		// Act
		NetTillerMetrics metrics = new(factory);

		// Assert
		Assert.Equal("GoldBull.NetTiller", metrics.Meter.Name);
		Assert.Equal(NetTillerTelemetryNames.VERSION, metrics.Meter.Version);
		Assert.Same(factory, metrics.Meter.Scope);
		Assert.Same(factory, metrics.MeterFactory);
		Assert.Equal(1, factory.MeterCount);
	}

	/// <summary>
	/// Verifies that without a meter factory the process-wide meter of the same name is used, and that it is shared.
	/// </summary>
	[Fact]
	public void Meter_WithoutAFactory_IsTheProcessWideMeterOfTheSameName()
	{
		// Arrange and Act
		NetTillerMetrics first = new(meterFactory: null);
		NetTillerMetrics second = new(meterFactory: null);

		// Assert
		Assert.Equal("GoldBull.NetTiller", first.Meter.Name);
		Assert.Equal(NetTillerTelemetryNames.VERSION, first.Meter.Version);
		Assert.Null(first.Meter.Scope);
		Assert.Same(first.Meter, second.Meter);
		Assert.Null(first.MeterFactory);
	}

	/// <summary>
	/// Verifies that the meter helper for plugins returns the meter of the engine, so a plugin's instruments land next to the instruments of the engine, both with and without a factory.
	/// </summary>
	[Fact]
	public void GetMeter_ReturnsTheMeterOfTheEngine()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		NetTillerMetrics withFactory = new(factory);
		NetTillerMetrics without = new(null);

		// Act
		Meter pluginWithFactory = NetTillerTelemetry.GetMeter(factory);
		Meter pluginWithout = NetTillerTelemetry.GetMeter(null);

		// Assert
		Assert.Same(withFactory.Meter, pluginWithFactory);
		Assert.Same(without.Meter, pluginWithout);
		Assert.Equal(1, factory.MeterCount);
	}

	/// <summary>
	/// Verifies that the duration histograms record milliseconds and offer bucket boundaries to the exporter.
	/// </summary>
	[Fact]
	public void DurationHistograms_RecordMillisecondsAndAdviseBuckets()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		using MeterObservation observation = MeterObservation.Of(factory);
		NetTillerMetrics metrics = new(factory);

		// Act
		metrics.ConnectFinished("linux", "success", TimeSpan.FromSeconds(1.5));
		metrics.CommandFinished("linux", "success", TimeSpan.FromMilliseconds(12));

		// Assert
		Assert.Equal(1500, Assert.Single(observation.Of("nettiller.session.connect.duration")).Value);
		Assert.Equal(12, Assert.Single(observation.Of("nettiller.command.duration")).Value);
		foreach (string name in (string[])["nettiller.session.connect.duration", "nettiller.command.duration"])
		{
			Histogram<double> histogram = Assert.IsType<Histogram<double>>(Assert.Single(observation.Instruments, instrument => instrument.Name == name).Instrument);
			Assert.Equal("ms", histogram.Unit);
			Assert.NotNull(histogram.Advice);
			IReadOnlyList<double> buckets = Assert.IsAssignableFrom<IReadOnlyList<double>>(histogram.Advice.HistogramBucketBoundaries);
			Assert.True(buckets.Count >= 10);
			Assert.Equal(buckets.Order(), buckets);
		}
	}

	/// <summary>
	/// Verifies the measurements of a successful connection and a failed one: counters, the duration, and the tags, exactly as the instruments have always recorded them.
	/// </summary>
	[Fact]
	public void Connect_RecordsAttemptsFailuresAndDurationWithTheKeptTags()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		using MeterObservation observation = MeterObservation.Of(factory);
		NetTillerMetrics metrics = new(factory);

		// Act
		metrics.ConnectStarted("cisco_ios");
		metrics.ConnectFinished("cisco_ios", "success", TimeSpan.FromMilliseconds(40));
		metrics.ConnectStarted("cisco_ios");
		metrics.ConnectFinished("cisco_ios", "auth", TimeSpan.FromMilliseconds(80));

		// Assert
		Assert.Equal(2, observation.Of("nettiller.session.connect.attempts").Count);
		ObservedMeasurement failure = Assert.Single(observation.Of("nettiller.session.connect.failures"));
		Assert.Equal("cisco_ios", failure.Tags["device.type"]);
		Assert.Equal("auth", failure.Tags["outcome"]);
		Assert.Equal(2, observation.Of("nettiller.session.connect.duration").Count);
		Assert.Equal(["success", "auth"], observation.Of("nettiller.session.connect.duration").Select(static m => (string)m.Tags["outcome"]!));
		Assert.Equal(["device.type"], observation.Of("nettiller.session.connect.attempts")[0].Tags.Keys);
	}

	/// <summary>
	/// Verifies the measurements of operations on an open session.
	/// </summary>
	[Fact]
	public void Command_RecordsRunsFailuresAndDurationWithTheKeptTags()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		using MeterObservation observation = MeterObservation.Of(factory);
		NetTillerMetrics metrics = new(factory);

		// Act
		metrics.CommandStarted("linux");
		metrics.CommandFinished("linux", NetTillerMetrics.OutcomeFor(new DeviceReadTimeoutException("timeout")), TimeSpan.FromSeconds(30));

		// Assert
		Assert.Single(observation.Of("nettiller.command.runs"));
		ObservedMeasurement failure = Assert.Single(observation.Of("nettiller.command.failures"));
		Assert.Equal("read_timeout", failure.Tags["outcome"]);
		Assert.Equal("linux", failure.Tags["device.type"]);
		Assert.Equal(30000, Assert.Single(observation.Of("nettiller.command.duration")).Value);
	}

	/// <summary>
	/// Verifies that an abandoned close is counted with the device type only, and that a success records no failure.
	/// </summary>
	[Fact]
	public void SessionDisposeAbandoned_IsCountedWithTheDeviceTypeOnly_AndSuccessRecordsNoFailure()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		using MeterObservation observation = MeterObservation.Of(factory);
		NetTillerMetrics metrics = new(factory);

		// Act
		metrics.SessionDisposeAbandoned("nokia_srl");
		metrics.CommandFinished("linux", "success", TimeSpan.FromMilliseconds(1));
		metrics.ConnectFinished("linux", "success", TimeSpan.FromMilliseconds(1));

		// Assert
		ObservedMeasurement abandoned = Assert.Single(observation.Of("nettiller.session.dispose.abandoned"));
		Assert.Equal(1, abandoned.Value);
		Assert.Equal(["device.type"], abandoned.Tags.Keys);
		Assert.Empty(observation.Of("nettiller.command.failures"));
		Assert.Empty(observation.Of("nettiller.session.connect.failures"));
	}

	/// <summary>
	/// Verifies that the open sessions gauge goes up and down with the device type as its only tag.
	/// </summary>
	[Fact]
	public void SessionActive_GoesUpAndDown()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		using MeterObservation observation = MeterObservation.Of(factory);
		NetTillerMetrics metrics = new(factory);

		// Act
		metrics.SessionOpened("linux");
		metrics.SessionOpened("linux");
		metrics.SessionClosed("linux");

		// Assert
		Assert.Equal([1d, 1d, -1d], observation.Of("nettiller.session.active").Select(static m => m.Value));
		Assert.All(observation.Of("nettiller.session.active"), static m => Assert.Equal(["device.type"], m.Tags.Keys));
		Assert.Equal("{session}", Assert.Single(observation.Instruments, static i => i.Name == "nettiller.session.active").Unit);
	}

	/// <summary>
	/// Verifies, over a workload that passes hostile device types and outcomes, that every measurement carries only allow-listed tag keys, that the tag keys of an instrument are exactly the ones the catalogue lists,
	/// and that the number of distinct tag values stays bounded however many different inputs there were.
	/// </summary>
	[Fact]
	public void Workload_WithHostileInput_StaysInsideTheTagAllowListAndTheValueSets()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		using MeterObservation observation = MeterObservation.Of(factory);
		NetTillerMetrics metrics = new(factory);
		string[] outcomes = ["success", "auth", "weird outcome with spaces", "sw01.example.com", string.Empty];

		// Act
		for (int index = 0; index < 400; index++)
		{
			string hostile = $"sw{index:D4}.example.com:{22 + index}";
			string outcome = outcomes[index % outcomes.Length];
			metrics.ConnectStarted(hostile);
			metrics.ConnectFinished(hostile, outcome, TimeSpan.FromMilliseconds(index));
			metrics.CommandStarted(hostile);
			metrics.CommandFinished(hostile, outcome, TimeSpan.FromMilliseconds(index));
			metrics.SessionDisposeAbandoned(hostile);
			metrics.SessionOpened(hostile);
			metrics.SessionClosed(hostile);
		}

		// Assert
		IReadOnlyList<ObservedMeasurement> all = observation.Measurements;
		Assert.NotEmpty(all);
		foreach (ObservedMeasurement measurement in all)
		{
			NetTillerInstrumentInfo info = Assert.Single(NetTillerTelemetryCatalog.Instruments, instrument => instrument.Name == measurement.Instrument);
			Assert.Equal(info.TagKeys.Order(StringComparer.Ordinal), measurement.Tags.Keys.Order(StringComparer.Ordinal));
			Assert.All(measurement.Tags.Keys, key => Assert.Contains(key, NetTillerTelemetryCatalog.MetricTagKeys));
			Assert.Equal("other", measurement.Tags["device.type"]);
			if (measurement.Tags.TryGetValue("outcome", out object? outcomeTag))
			{
				Assert.Contains((string)outcomeTag!, NetTillerTelemetryNames.Outcomes);
			}
		}

		Assert.Single(all.Select(static m => (string)m.Tags["device.type"]!).Distinct(StringComparer.Ordinal));
		Assert.True(all.Where(static m => m.Tags.ContainsKey("outcome")).Select(static m => (string)m.Tags["outcome"]!).Distinct(StringComparer.Ordinal).Count() <= NetTillerTelemetryNames.Outcomes.Count);
	}

	/// <summary>
	/// Verifies that every measurement updates the counters of the health snapshot, so metrics and health cannot disagree.
	/// </summary>
	[Fact]
	public void Measurements_UpdateTheHealthCounters()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		ManualTimeProvider time = new();
		NetTillerHealthCounters counters = new(time);
		NetTillerMetrics metrics = new(factory, counters);

		// Act
		metrics.ConnectStarted("linux");
		metrics.ConnectFinished("linux", "success", TimeSpan.FromMilliseconds(1));
		metrics.ConnectStarted("linux");
		metrics.ConnectFinished("linux", "connect", TimeSpan.FromMilliseconds(1));
		metrics.SessionOpened("linux");
		metrics.CommandStarted("linux");
		metrics.CommandFinished("linux", "mode", TimeSpan.FromMilliseconds(1));
		metrics.CommandStarted("linux");
		metrics.CommandFinished("linux", "success", TimeSpan.FromMilliseconds(1));
		metrics.SessionDisposeAbandoned("linux");
		NetTillerHealthSnapshot snapshot = counters.Snapshot(time.GetUtcNow());

		// Assert
		Assert.Equal(2, snapshot.ConnectAttempts);
		Assert.Equal(1, snapshot.ConnectFailures);
		Assert.Equal(2, snapshot.CommandRuns);
		Assert.Equal(1, snapshot.CommandFailures);
		Assert.Equal(1, snapshot.ActiveSessions);
		Assert.Equal(1, snapshot.AbandonedCloses);
	}
}
