// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Tests of the metrics the database activities emit: which instruments they record and that no measurement carries a per-call tag.
/// </summary>
/// <remarks>
/// A per-call identifier as a metric tag mints a new series on every execution and never writes to it again, so the measurements must carry no tags at all.
/// Other tests run activities on the shared product meter at the same time, so the assertions hold for every measurement the listener sees and look for the
/// instruments by name.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseActivitiesTelemetryTests
{
	/// <summary>
	/// Verifies that every instrument of every database activity records measurements, and that none of them carries a tag.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task Execute_Measurements_CarryNoTags()
	{
		// Arrange
		ConcurrentQueue<(string Instrument, int TagCount, string? FirstKey)> measurements = new();
		using MeterListener listener = new();
		listener.InstrumentPublished = static (instrument, meterListener) =>
		{
			if (instrument.Meter.Name == DTFxMeter.METER_NAME)
			{
				meterListener.EnableMeasurementEvents(instrument);
			}
		};
		listener.SetMeasurementEventCallback<long>((instrument, _, tags, _) => Record(measurements, instrument, tags));
		listener.SetMeasurementEventCallback<double>((instrument, _, tags, _) => Record(measurements, instrument, tags));
		listener.Start();
		using DatabaseTestHost host = new();

		// Act
		await host.Activities.ExecuteNonQueryV2Async("DELETE FROM t");
		await host.Activities.ExecuteQueryV2Async("SELECT 1");
		await host.Activities.ExecuteScalarV2Async("SELECT 1");

		// Assert
		(string Instrument, int TagCount, string? FirstKey)[] seen = [.. measurements];
		string[] expected =
		[
			"activity.db.execute.non_query.active",
			"activity.db.execute.non_query.duration",
			"activity.db.execute.query.active",
			"activity.db.execute.query.duration",
			"activity.db.execute.scalar.active",
			"activity.db.execute.scalar.duration",
		];
		Assert.All(expected, name => Assert.Contains(seen, measurement => measurement.Instrument == name));
		Assert.All(seen, measurement => Assert.True(measurement.TagCount == 0, $"'{measurement.Instrument}' was recorded with the tag '{measurement.FirstKey}'."));
	}

	/// <summary>
	/// Verifies that a meter factory is asked for the product meter, tagged with the provider name of the database.
	/// </summary>
	[Fact]
	public void Constructor_WithAMeterFactory_CreatesTheProductMeterTaggedWithTheProviderName()
	{
		// Arrange
		using RecordingMeterFactory meterFactory = new();

		// Act
		using DatabaseTestHost host = new(meterFactory: meterFactory);

		// Assert
		Meter meter = Assert.Single(meterFactory.Meters);
		Assert.Equal(DTFxMeter.METER_NAME, meter.Name);
		Assert.Equal("V1", meter.Version);
		KeyValuePair<string, object?> tag = Assert.Single(meter.Tags!);
		Assert.Equal("db.provider", tag.Key);
		Assert.Equal(host.ProviderName, tag.Value);
	}

	private static void Record(ConcurrentQueue<(string Instrument, int TagCount, string? FirstKey)> measurements, Instrument instrument, ReadOnlySpan<KeyValuePair<string, object?>> tags)
	{
		string? firstKey = tags.Length > 0 ? tags[0].Key : null;
		measurements.Enqueue((instrument.Name, tags.Length, firstKey));
	}
}
