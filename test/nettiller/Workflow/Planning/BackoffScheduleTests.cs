// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="BackoffSchedule"/>: the deterministic delays, the cap, the deadline clamp, and argument checks.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BackoffScheduleTests
{
	private static long[] Delays(BackoffSchedule schedule, int count) => [.. Enumerable.Range(0, count).Select(attempt => (long)schedule.DelayForAttempt(attempt).TotalMilliseconds)];

	#region DelayForAttempt

	/// <summary>
	/// Verifies the schedule for a doubling backoff: it grows geometrically and stops at the cap.
	/// </summary>
	[Fact]
	public void DelayForAttempt_Doubling_GrowsThenCaps()
	{
		// Arrange
		BackoffSchedule schedule = new(TimeSpan.FromSeconds(10), 2.0, TimeSpan.FromSeconds(60));

		// Act & Assert
		Assert.Equal([10_000L, 20_000, 40_000, 60_000, 60_000, 60_000], Delays(schedule, 6));
	}

	/// <summary>
	/// Verifies that a coefficient of one gives a constant delay.
	/// </summary>
	[Fact]
	public void DelayForAttempt_CoefficientOne_IsConstant()
	{
		// Arrange
		BackoffSchedule schedule = new(TimeSpan.FromMilliseconds(250), 1.0, TimeSpan.FromMinutes(5));

		// Act & Assert
		Assert.Equal([250L, 250, 250, 250], Delays(schedule, 4));
	}

	/// <summary>
	/// Verifies that fractional milliseconds are rounded half away from zero at every step, so the schedule is exactly reproducible.
	/// </summary>
	[Fact]
	public void DelayForAttempt_FractionalGrowth_RoundsAwayFromZeroPerStep()
	{
		// Arrange
		BackoffSchedule schedule = new(TimeSpan.FromSeconds(1), 1.5, TimeSpan.FromMinutes(1));

		// Act & Assert
		Assert.Equal([1000L, 1500, 2250, 3375, 5063, 7595], Delays(schedule, 6));
	}

	/// <summary>
	/// Verifies that an initial delay above the cap is cut to the cap.
	/// </summary>
	[Fact]
	public void DelayForAttempt_InitialAboveCap_UsesTheCap()
	{
		// Arrange
		BackoffSchedule schedule = new(TimeSpan.FromMinutes(10), 2.0, TimeSpan.FromSeconds(30));

		// Act & Assert
		Assert.Equal([30_000L, 30_000, 30_000], Delays(schedule, 3));
	}

	/// <summary>
	/// Verifies that a sub-millisecond initial delay is raised to one millisecond.
	/// </summary>
	[Fact]
	public void DelayForAttempt_SubMillisecondInitial_IsAtLeastOneMillisecond()
	{
		// Arrange
		BackoffSchedule schedule = new(TimeSpan.FromTicks(10), 2.0, TimeSpan.FromSeconds(1));

		// Act & Assert
		Assert.Equal([1L, 2, 4, 8], Delays(schedule, 4));
	}

	/// <summary>
	/// Verifies that a huge attempt index terminates at once and returns the cap.
	/// </summary>
	[Fact]
	public void DelayForAttempt_HugeIndex_ReturnsCap()
	{
		// Arrange
		BackoffSchedule schedule = new(TimeSpan.FromSeconds(1), 2.0, TimeSpan.FromSeconds(2));

		// Act
		TimeSpan delay = schedule.DelayForAttempt(int.MaxValue);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(2), delay);
	}

	/// <summary>
	/// Verifies that a coefficient too close to one to change the rounded delay leaves the delay at its fixed point, and that a huge index still terminates at once.
	/// </summary>
	[Fact]
	public void DelayForAttempt_CoefficientThatCannotGrowTheRoundedDelay_StaysAtTheFixedPoint()
	{
		// Arrange
		BackoffSchedule schedule = new(TimeSpan.FromSeconds(1), 1.0000001, TimeSpan.FromSeconds(2));

		// Act
		TimeSpan delay = schedule.DelayForAttempt(int.MaxValue);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(1), delay);
	}

	/// <summary>
	/// Verifies that the delays never decrease and never exceed the cap, and that two schedules with the same parameters agree.
	/// </summary>
	[Fact]
	public void DelayForAttempt_IsMonotonicCappedAndReproducible()
	{
		// Arrange
		BackoffSchedule first = new(TimeSpan.FromMilliseconds(7), 1.37, TimeSpan.FromSeconds(9));
		BackoffSchedule second = new(TimeSpan.FromMilliseconds(7), 1.37, TimeSpan.FromSeconds(9));

		// Act
		long[] delays = Delays(first, 80);

		// Assert
		Assert.Equal(delays, Delays(second, 80));
		Assert.Equal(delays.Order(), delays);
		Assert.All(delays, static delay => Assert.InRange(delay, 7, 9000));
		Assert.Equal(9000, delays[^1]);
	}

	/// <summary>
	/// Verifies that a negative attempt index is rejected.
	/// </summary>
	[Fact]
	public void DelayForAttempt_NegativeIndex_Throws()
	{
		// Arrange
		BackoffSchedule schedule = new(TimeSpan.FromSeconds(1), 2.0, TimeSpan.FromSeconds(10));

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => schedule.DelayForAttempt(-1));
	}

	#endregion

	#region NextDelay

	/// <summary>
	/// Verifies that the delay is clamped so that the wait ends exactly at the deadline, and that no delay is returned once the deadline has passed.
	/// </summary>
	[Theory]
	[InlineData(0, 0, 60, 10)]
	[InlineData(0, 55, 60, 5)]
	[InlineData(2, 50, 60, 10)]
	[InlineData(2, 59, 60, 1)]
	[InlineData(2, 60, 60, null)]
	[InlineData(2, 61, 60, null)]
	[InlineData(0, 0, 0, null)]
	public void NextDelay_DeadlineTable_ClampsOrGivesUp(int attempt, int elapsedSeconds, int timeoutSeconds, int? expectedSeconds)
	{
		// Arrange
		BackoffSchedule schedule = new(TimeSpan.FromSeconds(10), 1.0, TimeSpan.FromSeconds(10));

		// Act
		TimeSpan? delay = schedule.NextDelay(attempt, TimeSpan.FromSeconds(elapsedSeconds), TimeSpan.FromSeconds(timeoutSeconds));

		// Assert
		Assert.Equal(expectedSeconds is null ? null : TimeSpan.FromSeconds(expectedSeconds.Value), delay);
	}

	#endregion

	#region Constructor

	/// <summary>
	/// Verifies that a non-positive interval, a non-positive cap, or a coefficient below one (or not finite) is rejected.
	/// </summary>
	[Theory]
	[InlineData(0, 2.0, 10)]
	[InlineData(-1, 2.0, 10)]
	[InlineData(1, 2.0, 0)]
	[InlineData(1, 2.0, -5)]
	[InlineData(1, 0.99, 10)]
	[InlineData(1, double.NaN, 10)]
	[InlineData(1, double.PositiveInfinity, 10)]
	[InlineData(1, -3.0, 10)]
	public void Constructor_InvalidArguments_Throws(int initialSeconds, double coefficient, int maxSeconds)
	{
		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => new BackoffSchedule(TimeSpan.FromSeconds(initialSeconds), coefficient, TimeSpan.FromSeconds(maxSeconds)));
	}

	#endregion
}
