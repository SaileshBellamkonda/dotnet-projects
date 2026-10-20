// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

namespace GoldBull.DTFx.Core;

/// <summary>
/// Tests of <see cref="CleanupOrchestrationV2"/> on a simulated engine that replays the whole history on every turn: what its telemetry counts across replays, how it rejects input it cannot run and what it does when a purge fails.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CleanupOrchestrationV2Tests
{
	private static readonly DateTime _startedAt = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
	private static readonly TypelessJsonDataConverter _converter = new();

	private static OrchestrationSimulator.SimulationResult Run(CleanupOrchestrationV2Input input, TestMeterFactory meterFactory, Func<OrchestrationSimulator.ActivityCall, string> activityHandler)
	{
		OrchestrationSimulator simulator = new(() => new CleanupOrchestrationV2(meterFactory));
		return simulator.Run(
			DTFxCoreConstants.ORCHESTRATION_CLEANUP_NAME,
			DTFxCoreConstants.ORCHESTRATION_CLEANUP_VERSION_2,
			_converter.Serialize(input),
			_startedAt,
			activityHandler);
	}

	/// <summary>
	/// Verifies that the telemetry is recorded once per purge and once per generation however many times the engine replays the history: the engine replays the whole history on every turn.
	/// </summary>
	[Fact]
	public void Run_ReplayedOnEveryTurn_CountsEachPurgeAndTheGenerationOnce()
	{
		// Arrange
		using TestMeterFactory meterFactory = new();
		using MeasurementCollector collector = new(meterFactory);

		// Act
		OrchestrationSimulator.SimulationResult result = Run(new CleanupOrchestrationV2Input(), meterFactory, static _ => "3");

		// Assert
		Assert.Equal(OrchestrationStatus.ContinuedAsNew, result.Status);
		Assert.Equal(50, result.Calls.Count);
		Assert.Equal(Enumerable.Repeat(3L, 50), collector.ValuesOf("orchestration.cleanup.purged_entries"));
		Assert.Equal([1L, -1L], collector.ValuesOf("orchestration.cleanup.active"));
	}

	/// <summary>
	/// Verifies that a batch limit that is not positive fails the instance before anything is scheduled, instead of looping through fifty empty purges.
	/// </summary>
	/// <param name="limit">The batch limit.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	public void Run_LimitIsNotPositive_FailsBeforeSchedulingAnything(int limit)
	{
		// Arrange
		using TestMeterFactory meterFactory = new();
		using MeasurementCollector collector = new(meterFactory);

		// Act
		OrchestrationSimulator.SimulationResult result = Run(new CleanupOrchestrationV2Input { Limit = limit }, meterFactory, static _ => "0");

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, result.Status);
		Assert.Contains(nameof(CleanupOrchestrationV2Input.Limit), result.FailureMessage, StringComparison.Ordinal);
		Assert.Empty(result.Calls);
		Assert.Empty(result.Timers);
		Assert.Empty(collector.ValuesOf("orchestration.cleanup.active"));
	}

	/// <summary>
	/// Verifies that durations that do not parse, and a frequency that is not positive, fail the instance with one message that names every fault.
	/// </summary>
	[Fact]
	public void Run_DurationsCannotBeUsed_FailsNamingEveryFault()
	{
		// Arrange
		using TestMeterFactory meterFactory = new();
		CleanupOrchestrationV2Input input = new() { MaxAge = "seven days", Frequency = "PT0S", Limit = 0 };

		// Act
		OrchestrationSimulator.SimulationResult result = Run(input, meterFactory, static _ => "0");

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, result.Status);
		Assert.Contains(nameof(CleanupOrchestrationV2Input.MaxAge), result.FailureMessage, StringComparison.Ordinal);
		Assert.Contains(nameof(CleanupOrchestrationV2Input.Frequency), result.FailureMessage, StringComparison.Ordinal);
		Assert.Contains(nameof(CleanupOrchestrationV2Input.Limit), result.FailureMessage, StringComparison.Ordinal);
		Assert.Empty(result.Calls);
	}

	/// <summary>
	/// Verifies that a purge that fails is counted, waits one frequency and is retried for the same range, and that the cursor moves on only after a purge succeeded.
	/// </summary>
	[Fact]
	public void Run_PurgeFails_RetriesTheSameRangeAfterWaitingAndCountsTheFailure()
	{
		// Arrange
		using TestMeterFactory meterFactory = new();
		using MeasurementCollector collector = new(meterFactory);
		int calls = 0;

		// Act
		OrchestrationSimulator.SimulationResult result = Run(new CleanupOrchestrationV2Input(), meterFactory, _ =>
		{
			calls++;
			return calls == 1 ? throw new InvalidOperationException("storage unreachable") : "0";
		});

		// Assert
		DateTime first = result.Calls[0].FirstArgumentAsTime;
		Assert.Equal(first, result.Calls[1].FirstArgumentAsTime);
		Assert.Equal(first.AddMinutes(30), result.Calls[2].FirstArgumentAsTime);
		Assert.Equal(_startedAt.AddMinutes(30), result.Timers[0]);
		Assert.Equal([1L], collector.ValuesOf("orchestration.cleanup.purge_failures"));

		// The failed iteration used up one of the 50 iterations of the generation and recorded no purge.
		Assert.Equal(Enumerable.Repeat(0L, 49), collector.ValuesOf("orchestration.cleanup.purged_entries"));
	}
}
