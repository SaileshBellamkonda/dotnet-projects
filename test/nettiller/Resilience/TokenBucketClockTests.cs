// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Resilience.TokenBucketFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of how the token bucket guard reads the clock when the clock is not a well-behaved one: a clock that goes back, and a clock whose tick does not divide the refill interval. The clock ticks a thousand times a second and a test moves it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenBucketClockTests
{
	private const long TICKS_PER_SECOND = 1000;

	private static TokenBucketGuard Guard(SettableClock clock, int burst, TimeSpan refill) =>
		new(new TokenBucketOptions { Burst = burst, RefillInterval = refill }, clock, rejected: null);

	/// <summary>
	/// Verifies that a clock that goes back does not let a bucket earn the distance it went back, and does not stall it either: the refill is counted from the new time, so one interval after the clock was seen at its new time one attempt is back, not before.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheClockMovesBackwards_CountsTheRefillFromTheNewTime()
	{
		// Arrange
		SettableClock clock = new(TICKS_PER_SECOND, start: 100_000);
		TokenBucketGuard guard = Guard(clock, burst: 2, TimeSpan.FromSeconds(10));
		ConnectionAttempt attempt = Attempt();
		Assert.Equal(2, await AllowedInARowAsync(guard, attempt));

		// Act
		clock.Set(40_000);
		bool atTheNewTime = (await AskAsync(guard, attempt)).Allowed;
		clock.Set(40_000 + 9_999);
		bool shortOfTheInterval = (await AskAsync(guard, attempt)).Allowed;
		clock.Set(40_000 + 10_000);
		bool atTheInterval = (await AskAsync(guard, attempt)).Allowed;
		bool againAtOnce = (await AskAsync(guard, attempt)).Allowed;

		// Assert
		Assert.Equal<bool>([false, false, true, false], [atTheNewTime, shortOfTheInterval, atTheInterval, againAtOnce]);
	}

	/// <summary>
	/// Verifies that an interval that is not a whole number of ticks is rounded up, never down: with a tick of a millisecond and an interval of one and a half, an attempt comes back after two ticks and not after one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WithAnIntervalThatIsNotAWholeNumberOfTicks_RoundsTheIntervalUp()
	{
		// Arrange
		SettableClock clock = new(TICKS_PER_SECOND);
		TokenBucketGuard guard = Guard(clock, burst: 1, TimeSpan.FromMilliseconds(1.5));
		ConnectionAttempt attempt = Attempt();
		Assert.True((await AskAsync(guard, attempt)).Allowed);

		// Act
		clock.Advance(1);
		bool afterOneTick = (await AskAsync(guard, attempt)).Allowed;
		clock.Advance(1);
		bool afterTwoTicks = (await AskAsync(guard, attempt)).Allowed;

		// Assert
		Assert.False(afterOneTick);
		Assert.True(afterTwoTicks);
	}
}
