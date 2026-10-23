// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the shorter-of-two-times rule that the reads and the waits of a session share.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TimeSpanMathTests
{
	/// <summary>
	/// Verifies that the shorter time is returned whichever side it is on.
	/// </summary>
	/// <param name="firstMilliseconds">The first time, in milliseconds.</param>
	/// <param name="secondMilliseconds">The second time, in milliseconds.</param>
	/// <param name="expectedMilliseconds">The expected result, in milliseconds.</param>
	[Theory]
	[InlineData(100, 500, 100)]
	[InlineData(500, 100, 100)]
	[InlineData(1, 30000, 1)]
	[InlineData(30000, 1, 1)]
	public void Min_TwoPositiveTimes_ReturnsTheShorterOne(int firstMilliseconds, int secondMilliseconds, int expectedMilliseconds)
	{
		// Arrange
		TimeSpan first = TimeSpan.FromMilliseconds(firstMilliseconds);
		TimeSpan second = TimeSpan.FromMilliseconds(secondMilliseconds);

		// Act
		TimeSpan result = TimeSpanMath.Min(first, second);

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), result);
	}

	/// <summary>
	/// Verifies that two equal times give that time, also when it is zero.
	/// </summary>
	/// <param name="milliseconds">The time, in milliseconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(250)]
	[InlineData(-1)]
	public void Min_EqualTimes_ReturnsThatTime(int milliseconds)
	{
		// Arrange
		TimeSpan time = TimeSpan.FromMilliseconds(milliseconds);

		// Act
		TimeSpan result = TimeSpanMath.Min(time, TimeSpan.FromMilliseconds(milliseconds));

		// Assert
		Assert.Equal(time, result);
	}

	/// <summary>
	/// Verifies that zero is shorter than a positive time and is returned as zero, so a caller that lets the remaining time run out still sees zero.
	/// </summary>
	[Fact]
	public void Min_ZeroAndAPositiveTime_ReturnsZero()
	{
		// Arrange
		TimeSpan positive = TimeSpan.FromSeconds(1);

		// Act
		TimeSpan zeroFirst = TimeSpanMath.Min(TimeSpan.Zero, positive);
		TimeSpan zeroSecond = TimeSpanMath.Min(positive, TimeSpan.Zero);

		// Assert
		Assert.Equal(TimeSpan.Zero, zeroFirst);
		Assert.Equal(TimeSpan.Zero, zeroSecond);
	}

	/// <summary>
	/// Verifies that a negative time (a deadline that has already passed) is returned as it is, with no floor of zero or of one millisecond.
	/// </summary>
	[Fact]
	public void Min_ANegativeTimeAndAPositiveTime_ReturnsTheNegativeTimeUnchanged()
	{
		// Arrange
		TimeSpan negative = TimeSpan.FromMilliseconds(-250);
		TimeSpan positive = TimeSpan.FromSeconds(1);

		// Act
		TimeSpan negativeFirst = TimeSpanMath.Min(negative, positive);
		TimeSpan negativeSecond = TimeSpanMath.Min(positive, negative);

		// Assert
		Assert.Equal(negative, negativeFirst);
		Assert.Equal(negative, negativeSecond);
	}

	/// <summary>
	/// Verifies that the shorter of two negative times is returned, and that zero is longer than a negative time.
	/// </summary>
	[Fact]
	public void Min_NegativeTimes_ReturnsTheMoreNegativeOne()
	{
		// Arrange
		TimeSpan slightlyNegative = TimeSpan.FromMilliseconds(-10);
		TimeSpan veryNegative = TimeSpan.FromSeconds(-5);

		// Act
		TimeSpan between = TimeSpanMath.Min(slightlyNegative, veryNegative);
		TimeSpan withZero = TimeSpanMath.Min(TimeSpan.Zero, slightlyNegative);

		// Assert
		Assert.Equal(veryNegative, between);
		Assert.Equal(slightlyNegative, withZero);
	}

	/// <summary>
	/// Verifies that the infinite time is compared as the number it is (minus one millisecond): it is shorter than any positive time and than zero, so a caller that gives it the meaning "no limit" must decide that before the call.
	/// </summary>
	[Fact]
	public void Min_InfiniteTimeSpan_IsComparedAsMinusOneMillisecond()
	{
		// Arrange
		TimeSpan positive = TimeSpan.FromSeconds(30);

		// Act
		TimeSpan withPositive = TimeSpanMath.Min(Timeout.InfiniteTimeSpan, positive);
		TimeSpan positiveFirst = TimeSpanMath.Min(positive, Timeout.InfiniteTimeSpan);
		TimeSpan withZero = TimeSpanMath.Min(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
		TimeSpan withItself = TimeSpanMath.Min(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

		// Assert
		Assert.Equal(Timeout.InfiniteTimeSpan, withPositive);
		Assert.Equal(Timeout.InfiniteTimeSpan, positiveFirst);
		Assert.Equal(Timeout.InfiniteTimeSpan, withZero);
		Assert.Equal(Timeout.InfiniteTimeSpan, withItself);
	}

	/// <summary>
	/// Verifies that the extremes of the type are handled without overflow.
	/// </summary>
	[Fact]
	public void Min_ExtremeValues_ReturnsTheLowerOne()
	{
		// Arrange
		TimeSpan day = TimeSpan.FromDays(1);

		// Act
		TimeSpan withMaxValue = TimeSpanMath.Min(TimeSpan.MaxValue, day);
		TimeSpan withMinValue = TimeSpanMath.Min(day, TimeSpan.MinValue);

		// Assert
		Assert.Equal(day, withMaxValue);
		Assert.Equal(TimeSpan.MinValue, withMinValue);
	}
}
