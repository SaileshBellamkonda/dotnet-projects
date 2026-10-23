// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Tests of <see cref="RollingEventCounter"/>: what a window counts, when an event is forgotten, and that a bucket is reused cleanly once its slot of time has passed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RollingEventCounterTests
{
	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that a counter that saw nothing counts nothing, however long the window.
	/// </summary>
	[Fact]
	public void Sum_WithNoEvents_IsZero()
	{
		// Arrange
		RollingEventCounter counter = new(_time);

		// Act
		long total = counter.Sum(RollingEventCounter.MaxWindow);

		// Assert
		Assert.Equal(0, total);
	}

	/// <summary>
	/// Verifies that the events of different moments inside the window add up.
	/// </summary>
	[Fact]
	public void Sum_AddsTheEventsOfTheWindow()
	{
		// Arrange
		RollingEventCounter counter = new(_time);

		// Act
		counter.Add();
		counter.Add(2);
		_time.Advance(TimeSpan.FromMinutes(1));
		counter.Add();
		long total = counter.Sum(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(4, total);
	}

	/// <summary>
	/// Verifies where the window ends: an event is still inside a window of five minutes after 290 seconds (the bucket of the event is the thirtieth bucket back) and has left it after 300 seconds.
	/// </summary>
	/// <param name="seconds">The time that passes after the event.</param>
	/// <param name="expected">The events the window of five minutes counts.</param>
	[Theory]
	[InlineData(0, 1)]
	[InlineData(290, 1)]
	[InlineData(300, 0)]
	[InlineData(3000, 0)]
	public void Sum_ForgetsAnEventOnceItsBucketLeavesTheWindow(int seconds, long expected)
	{
		// Arrange
		RollingEventCounter counter = new(_time);
		counter.Add();

		// Act
		_time.Advance(TimeSpan.FromSeconds(seconds));
		long total = counter.Sum(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(expected, total);
	}

	/// <summary>
	/// Verifies that a window that is not a whole number of buckets is rounded up: fifteen seconds cover two buckets, so an event of the previous bucket is still inside.
	/// </summary>
	[Fact]
	public void Sum_WithAWindowOfPartOfABucket_RoundsUpToWholeBuckets()
	{
		// Arrange
		RollingEventCounter counter = new(_time);
		counter.Add();
		_time.Advance(TimeSpan.FromSeconds(10));

		// Act
		long total = counter.Sum(TimeSpan.FromSeconds(15));

		// Assert
		Assert.Equal(1, total);
	}

	/// <summary>
	/// Verifies that a longer window still sees an event that a shorter one has forgotten.
	/// </summary>
	[Fact]
	public void Sum_WithALongerWindow_StillSeesTheEvent()
	{
		// Arrange
		RollingEventCounter counter = new(_time);
		counter.Add();
		_time.Advance(TimeSpan.FromMinutes(20));

		// Act
		long shortWindow = counter.Sum(TimeSpan.FromMinutes(5));
		long longWindow = counter.Sum(TimeSpan.FromMinutes(30));

		// Assert
		Assert.Equal(0, shortWindow);
		Assert.Equal(1, longWindow);
	}

	/// <summary>
	/// Verifies that a window of zero still counts the bucket that is running now, so a query is never blind.
	/// </summary>
	[Fact]
	public void Sum_WithAWindowOfZero_CountsTheRunningBucket()
	{
		// Arrange
		RollingEventCounter counter = new(_time);
		counter.Add();

		// Act
		long total = counter.Sum(TimeSpan.Zero);

		// Assert
		Assert.Equal(1, total);
	}

	/// <summary>
	/// Verifies that a window longer than the history is answered as the history: an event of 59 minutes ago is counted, one of 61 minutes ago is not.
	/// </summary>
	/// <param name="minutes">The time that passes after the event.</param>
	/// <param name="expected">The events counted by a window of ten days.</param>
	[Theory]
	[InlineData(59, 1)]
	[InlineData(61, 0)]
	public void Sum_WithAWindowBeyondTheHistory_AnswersTheHistory(int minutes, long expected)
	{
		// Arrange
		RollingEventCounter counter = new(_time);
		counter.Add();
		_time.Advance(TimeSpan.FromMinutes(minutes));

		// Act
		long total = counter.Sum(TimeSpan.FromDays(10));

		// Assert
		Assert.Equal(expected, total);
	}

	/// <summary>
	/// Verifies that a window that is the history, or longer, is answered as the history, down to the longest window a <see cref="TimeSpan"/> can hold: an event of 3590 seconds ago (the 360th bucket back) is counted and one of
	/// 3600 seconds ago is not, and a window of one tick less than the history still reaches the 360th bucket.
	/// </summary>
	/// <param name="ticks">The ticks of the window: the longest a <see cref="TimeSpan"/> holds, one tick above the history, the history (one hour) and one tick below it.</param>
	[Theory]
	[InlineData(long.MaxValue)]
	[InlineData(36_000_000_001L)]
	[InlineData(36_000_000_000L)]
	[InlineData(35_999_999_999L)]
	public void Sum_WithAWindowOfTheHistoryOrLonger_AnswersTheWholeHistory(long ticks)
	{
		// Arrange
		RollingEventCounter counter = new(_time);
		counter.Add();
		_time.Advance(TimeSpan.FromSeconds(3590));
		long within = counter.Sum(TimeSpan.FromTicks(ticks));
		_time.Advance(TimeSpan.FromSeconds(10));

		// Act
		long beyond = counter.Sum(TimeSpan.FromTicks(ticks));

		// Assert
		Assert.Equal(1, within);
		Assert.Equal(0, beyond);
	}

	/// <summary>
	/// Verifies that a bucket that is reused an hour later starts from zero, so the old events do not come back.
	/// </summary>
	[Fact]
	public void Add_WhenTheBucketIsReusedAnHourLater_DoesNotCarryTheOldCount()
	{
		// Arrange
		RollingEventCounter counter = new(_time);
		counter.Add(5);
		_time.Advance(RollingEventCounter.MaxWindow);

		// Act
		counter.Add();
		long total = counter.Sum(RollingEventCounter.MaxWindow);

		// Assert
		Assert.Equal(1, total);
	}

	/// <summary>
	/// Verifies that events from many threads are all counted.
	/// </summary>
	[Fact]
	public async Task Add_FromManyThreads_CountsEveryEvent()
	{
		// Arrange
		RollingEventCounter counter = new(_time);
		const int Workers = 8;
		const int PerWorker = 2_000;

		// Act
		await Task.WhenAll(Enumerable.Range(0, Workers).Select(_ => Task.Run(
			() =>
			{
				for (int i = 0; i < PerWorker; i++)
				{
					counter.Add();
				}
			},
			TestContext.Current.CancellationToken)));
		long total = counter.Sum(TimeSpan.FromMinutes(1));

		// Assert
		Assert.Equal(Workers * PerWorker, total);
	}
}
