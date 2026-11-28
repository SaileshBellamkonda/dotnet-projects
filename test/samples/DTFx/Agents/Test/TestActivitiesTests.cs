// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Activities.Impl;
using GoldBull.Agent.DTFx.Test.Models;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// Behaviour tests of the sample's <see cref="TestActivities"/> implementation, called directly: what each version answers, which measurement it records, and when it raises the
/// simulated failure of <see cref="TestFlags.OnErrorRaiseException"/>.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestActivitiesTests : IDisposable
{
	private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();

	/// <inheritdoc/>
	public void Dispose() => _services.Dispose();

	private IMeterFactory MeterFactory => _services.GetRequiredService<IMeterFactory>();

	private TestActivities CreateActivities() => new(NullLogger<TestActivities>.Instance, MeterFactory);

	/// <summary>
	/// Verifies that the first version answers with the input it was given and records exactly one measurement on the counter of its own version's meter.
	/// </summary>
	[Fact]
	public async Task ActivityV1Async_WithAnInput_ReturnsTheInputAndRecordsOneMeasurementOnItsOwnMeter()
	{
		// Arrange
		using MeasurementCollector measurements = new(MeterFactory, nameof(TestActivities));
		TestModel01 input = new("service1", DateTime.UtcNow, TestFlags.None);

		// Act
		TestModel01 result = await CreateActivities().ActivityV1Async(input);

		// Assert
		Assert.Same(input, result);
		MeasurementCollector.Recorded measurement = Assert.Single(measurements.Measurements);
		Assert.Equal("V1", measurement.MeterVersion);
		Assert.Equal("test_activity", measurement.Instrument);
		Assert.Equal(1, measurement.Value);
	}

	/// <summary>
	/// Verifies that the second version completes and records exactly one measurement on the counter of its own version's meter, not on the first version's.
	/// </summary>
	[Fact]
	public async Task ActivityV2Async_WithAnInput_RecordsOneMeasurementOnItsOwnMeter()
	{
		// Arrange
		using MeasurementCollector measurements = new(MeterFactory, nameof(TestActivities));
		TestModel01 input = new("service2", DateTime.UtcNow, TestFlags.None);

		// Act
		await CreateActivities().ActivityV2Async(input, ["name"]);

		// Assert
		MeasurementCollector.Recorded measurement = Assert.Single(measurements.Measurements);
		Assert.Equal("V2", measurement.MeterVersion);
		Assert.Equal(1, measurement.Value);
	}

	/// <summary>
	/// Verifies that the first version raises the simulated failure when the flag asks for it and the start time is not at least thirty seconds ahead, and that it answers normally when
	/// the start lies further ahead.
	/// </summary>
	/// <param name="startOffsetSeconds">The start time, in seconds from now.</param>
	/// <param name="expectFailure">Whether the activity must fail.</param>
	[Theory]
	[InlineData(-3600, true)]
	[InlineData(0, true)]
	[InlineData(3600, false)]
	public async Task ActivityV1Async_WithTheFailureFlag_FailsOnlyWhenTheStartIsLessThanThirtySecondsAhead(int startOffsetSeconds, bool expectFailure)
	{
		// Arrange
		TestModel01 input = new("service1", DateTime.UtcNow.AddSeconds(startOffsetSeconds), TestFlags.OnErrorRaiseException);

		// Act
		Task<TestModel01> call = CreateActivities().ActivityV1Async(input);

		// Assert
		if (expectFailure)
		{
			DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => call);
			Assert.Equal("Error in activity", failure.Message);
		}
		else
		{
			Assert.Same(input, await call);
		}
	}

	/// <summary>
	/// Verifies that the second version raises the same simulated failure as the first when the flag asks for it and the start is imminent.
	/// </summary>
	[Fact]
	public async Task ActivityV2Async_WithTheFailureFlagAndAnImminentStart_Fails()
	{
		// Arrange
		TestModel01 input = new("service2", DateTime.UtcNow, TestFlags.OnErrorRaiseException);

		// Act
		Task call = CreateActivities().ActivityV2Async(input, []);

		// Assert
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => call);
		Assert.Equal("Error in activity", failure.Message);
	}

	/// <summary>
	/// Verifies that the generic version parses a JSON text into the model the caller asks for.
	/// </summary>
	[Fact]
	public async Task ActivityV3Async_WithAJsonText_ParsesItIntoTheRequestedModel()
	{
		// Arrange
		const string JSON = """{ "ServiceName": "service1", "Start": "2025-12-31T23:59:59Z", "Flags": 8 }""";

		// Act
		TestModel01? result = await CreateActivities().ActivityV3Async<TestModel01>(JSON);

		// Assert
		Assert.NotNull(result);
		Assert.Equal("service1", result.ServiceName);
		Assert.Equal(new DateTime(2025, 12, 31, 23, 59, 59, DateTimeKind.Utc), result.Start.ToUniversalTime());
		Assert.Equal(TestFlags.OnErrorRaiseException, result.Flags);
	}

	/// <summary>
	/// Verifies that the generic version rejects a missing JSON text at the call, before it returns a task.
	/// </summary>
	[Fact]
	public void ActivityV3Async_WithoutAJsonText_ThrowsArgumentNullException()
	{
		// Arrange
		TestActivities activities = CreateActivities();

		// Act
		void Call()
		{
			_ = activities.ActivityV3Async<TestModel01>(null!);
		}

		// Assert
		_ = Assert.Throws<ArgumentNullException>(Call);
	}
}
