// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Http.Internal;

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Telemetry tests of <see cref="JsonHttpActivities"/>: which meter and instruments it uses, and that its measurements carry no tags.
/// </summary>
/// <remarks>
/// A tag whose value is different for every call (an execution identifier, a fresh GUID) mints a new metric series per measurement, so the instruments of this family are untagged.
/// Every test but the shared-meter one builds the activities over a <see cref="TestMeterFactory"/>, which keeps the measurements of parallel tests apart.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpActivitiesTelemetryTests
{
	private static readonly string[] _instrumentVerbs = ["get", "post", "put", "patch", "delete"];
	private static readonly string[] _instrumentSuffixes = ["runs", "failures", "active"];

	/// <summary>
	/// Verifies that a successful call counts one run, brings the active counter up and back down, records no failure and tags nothing.
	/// </summary>
	/// <param name="verb">The verb under test.</param>
	/// <param name="instrumentVerb">The verb as the instrument names spell it.</param>
	[Theory]
	[InlineData("GET", "get")]
	[InlineData("POST", "post")]
	[InlineData("PUT", "put")]
	[InlineData("PATCH", "patch")]
	[InlineData("DELETE", "delete")]
	public async Task Verb_OnSuccess_CountsOneRunAndBalancesTheActiveCounter(string verb, string instrumentVerb)
	{
		// Arrange
		using TestMeterFactory meterFactory = new();
		using MeasurementCollector collector = new(meterFactory);
		JsonHttpActivities activities = new(new FakeJsonHttpClient(), JmesPathEngine.Default, logger: null, meterFactory);

		// Act
		await ActivityInvoker.InvokeAsync(activities, verb, new JsonHttpRequestV1("resource"));

		// Assert
		long[] one = [1];
		long[] upThenDown = [1, -1];
		Assert.Equal(one, collector.ValuesOf($"activity.json_http_{instrumentVerb}.runs"));
		Assert.Empty(collector.ValuesOf($"activity.json_http_{instrumentVerb}.failures"));
		Assert.Equal(upThenDown, collector.ValuesOf($"activity.json_http_{instrumentVerb}.active"));
		Assert.All(collector.Measurements, static measurement => Assert.Equal(0, measurement.TagCount));
	}

	/// <summary>
	/// Verifies that a failed call counts one run and one failure, still balances the active counter and tags nothing.
	/// </summary>
	/// <param name="verb">The verb under test.</param>
	/// <param name="instrumentVerb">The verb as the instrument names spell it.</param>
	[Theory]
	[InlineData("GET", "get")]
	[InlineData("POST", "post")]
	[InlineData("PUT", "put")]
	[InlineData("PATCH", "patch")]
	[InlineData("DELETE", "delete")]
	public async Task Verb_OnFailure_CountsOneRunAndOneFailureAndBalancesTheActiveCounter(string verb, string instrumentVerb)
	{
		// Arrange
		using TestMeterFactory meterFactory = new();
		using MeasurementCollector collector = new(meterFactory);
		FakeJsonHttpClient client = new() { Respond = static _ => throw new HttpRequestException("connection refused") };
		JsonHttpActivities activities = new(client, JmesPathEngine.Default, logger: null, meterFactory);

		// Act
		await Assert.ThrowsAsync<DurableTaskFailureException>(() => ActivityInvoker.InvokeAsync(activities, verb, new JsonHttpRequestV1("resource")));

		// Assert
		long[] one = [1];
		long[] upThenDown = [1, -1];
		Assert.Equal(one, collector.ValuesOf($"activity.json_http_{instrumentVerb}.runs"));
		Assert.Equal(one, collector.ValuesOf($"activity.json_http_{instrumentVerb}.failures"));
		Assert.Equal(upThenDown, collector.ValuesOf($"activity.json_http_{instrumentVerb}.active"));
		Assert.All(collector.Measurements, static measurement => Assert.Equal(0, measurement.TagCount));
	}

	/// <summary>
	/// Verifies that two calls count two runs on the same untagged series.
	/// </summary>
	[Fact]
	public async Task GetV1Async_CalledTwice_CountsTwoRunsOnTheSameSeries()
	{
		// Arrange
		using TestMeterFactory meterFactory = new();
		using MeasurementCollector collector = new(meterFactory);
		JsonHttpActivities activities = new(new FakeJsonHttpClient(), JmesPathEngine.Default, logger: null, meterFactory);

		// Act
		await activities.GetV1Async(new JsonHttpRequestV1("first"));
		await activities.GetV1Async(new JsonHttpRequestV1("second"));

		// Assert
		long[] oneEach = [1, 1];
		Assert.Equal(oneEach, collector.ValuesOf("activity.json_http_get.runs"));
		Assert.All(collector.Measurements, static measurement => Assert.Equal(0, measurement.TagCount));
	}

	/// <summary>
	/// Verifies that the activities create exactly one meter, named after the DTFx product, and fifteen instruments on it.
	/// </summary>
	[Fact]
	public void Constructor_WithAMeterFactory_CreatesTheDTFxMeterAndFifteenInstruments()
	{
		// Arrange
		using TestMeterFactory meterFactory = new();
		using MeasurementCollector collector = new(meterFactory);

		// Act
		JsonHttpActivities activities = new(new FakeJsonHttpClient(), JmesPathEngine.Default, logger: null, meterFactory);

		// Assert
		Assert.NotNull(activities);
		Meter meter = Assert.Single(meterFactory.Meters);
		Assert.Equal(DTFxMeter.METER_NAME, meter.Name);
		Assert.Equal("V1", meter.Version);
		List<string> expected = [];
		foreach (string verb in _instrumentVerbs)
		{
			foreach (string suffix in _instrumentSuffixes)
			{
				expected.Add($"activity.json_http_{verb}.{suffix}");
			}
		}

		expected.Sort(StringComparer.Ordinal);
		string[] actual = [.. collector.InstrumentNames.Order(StringComparer.Ordinal)];
		Assert.Equal<string>(expected, actual);
	}

	/// <summary>
	/// Verifies that without a meter factory the activities use the process-wide DTFx meter.
	/// </summary>
	[Fact]
	public async Task GetV1Async_WithoutAMeterFactory_RecordsOnTheSharedDTFxMeter()
	{
		// Arrange
		using MeasurementCollector collector = new(static meter => ReferenceEquals(meter, DTFxMeter.Instance));
		JsonHttpActivities activities = new(new FakeJsonHttpClient(), JmesPathEngine.Default, logger: null, meterFactory: null);

		// Act
		await activities.DeleteV1Async(new JsonHttpRequestV1("resource"));

		// Assert
		long[] one = [1];
		Assert.Equal(one, collector.ValuesOf("activity.json_http_delete.runs"));
	}
}
