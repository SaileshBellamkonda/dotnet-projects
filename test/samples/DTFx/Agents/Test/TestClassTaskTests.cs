// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Activities;
using GoldBull.Agent.DTFx.Test.Models;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// Behaviour tests of the sample's class-based <see cref="TestClassTask"/> activity, run through the same entry point the Durable Task worker uses for an activity
/// (<see cref="TaskActivity.RunAsync(TaskContext, string)"/>): the activity input arrives as a serialized argument list and the result leaves serialized.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestClassTaskTests : IDisposable
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();

	/// <inheritdoc/>
	public void Dispose() => _services.Dispose();

	private IMeterFactory MeterFactory => _services.GetRequiredService<IMeterFactory>();

	private TestClassTask CreateTask() => new(NullLogger<TestClassTask>.Instance, MeterFactory);

	// The worker hands an activity its input as a JSON array holding the one argument.
	private static string ArgumentList(TestModel01 input) => $"[{_converter.Serialize(input)}]";

	private static TaskContext CreateContext() => new(new OrchestrationInstance { InstanceId = "agent-dtfx-task", ExecutionId = "execution" });

	/// <summary>
	/// Verifies that an input without the failure flag completes with an empty result and records exactly one measurement on the activity's counter.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithAnInputWithoutTheFailureFlag_ReturnsAnEmptyResultAndRecordsOneMeasurement()
	{
		// Arrange
		using MeasurementCollector measurements = new(MeterFactory, nameof(TestClassTask));
		TestModel01 input = new("service1", DateTime.UtcNow, TestFlags.None);

		// Act
		string result = await CreateTask().RunAsync(CreateContext(), ArgumentList(input));

		// Assert
		Assert.NotNull(DurableTaskTestHost.Decode<EmptyResult>(result));
		MeasurementCollector.Recorded measurement = Assert.Single(measurements.Measurements);
		Assert.Equal("v1", measurement.MeterVersion);
		Assert.Equal("test_class_activity", measurement.Instrument);
		Assert.Equal(1, measurement.Value);
	}

	/// <summary>
	/// Verifies that an input with <see cref="TestFlags.OnErrorRaiseException"/> fails the task with the activity's own reason.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithTheFailureFlag_FailsTheTaskWithTheActivityReason()
	{
		// Arrange
		TestModel01 input = new("service1", DateTime.UtcNow, TestFlags.OnErrorRaiseException);

		// Act
		Task<string> call = CreateTask().RunAsync(CreateContext(), ArgumentList(input));

		// Assert
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => call);
		Assert.Equal("Testing exception", failure.Message);
	}
}
