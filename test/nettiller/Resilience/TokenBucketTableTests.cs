// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;
using static GoldBull.NetTiller.Resilience.TokenBucketFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the search of the full table for buckets that are full again: it runs once for a run of refused new devices and again only when a bucket can have refilled, a bucket that is still in use is never dropped, and what can make a bucket fuller sooner
/// (a token that is given back, a clock that went back) makes the next new device search again. The search is counted by the guard, so a test sees how often it ran.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenBucketTableTests
{
	private static readonly TimeSpan _hour = TimeSpan.FromSeconds(3600);

	// A table of two buckets of one attempt that come back after an hour, both used up at the start of the clock.
	private static async Task<(TokenBucketGuard Guard, ManualTimeProvider Clock)> SaturatedAsync()
	{
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 1, refillSeconds: 3600, maxKeys: 2);
		Assert.True((await AskAsync(guard, Attempt("edge-1"))).Allowed);
		Assert.True((await AskAsync(guard, Attempt("edge-2"))).Allowed);
		return (guard, clock);
	}

	/// <summary>
	/// Verifies that a run of new devices that a full table refuses searches the table once, not once for each of them: while no bucket can be full yet, a search would find nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForManyNewDevicesOnASaturatedTable_SearchesTheTableOnce()
	{
		// Arrange
		(TokenBucketGuard guard, _) = await SaturatedAsync();
		List<string> codes = [];

		// Act
		for (int device = 3; device < 53; device++)
		{
			codes.Add((await AskAsync(guard, Attempt($"edge-{device}"))).ReasonCode);
		}

		// Assert
		Assert.Equal(50, codes.Count(static code => code == "ratelimit.saturated"));
		Assert.Equal(1, guard.Sweeps);
		Assert.Equal(2, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that the table is searched again exactly when the first bucket can be full: one tick before, a new device is refused without a search; at that time the search runs, drops the buckets that are full and lets the new device in.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_OnASaturatedTable_SearchesAgainWhenTheFirstBucketCanBeFull()
	{
		// Arrange
		(TokenBucketGuard guard, ManualTimeProvider clock) = await SaturatedAsync();
		Assert.Equal("ratelimit.saturated", (await AskAsync(guard, Attempt("edge-3"))).ReasonCode);
		clock.Advance(_hour - TimeSpan.FromTicks(1));

		// Act
		ConnectionGuardDecision oneTickBefore = await AskAsync(guard, Attempt("edge-4"));
		int sweepsBefore = guard.Sweeps;
		clock.Advance(TimeSpan.FromTicks(1));
		ConnectionGuardDecision atTheTime = await AskAsync(guard, Attempt("edge-5"));

		// Assert
		Assert.Equal("ratelimit.saturated", oneTickBefore.ReasonCode);
		Assert.Equal(1, sweepsBefore);
		Assert.True(atTheTime.Allowed);
		Assert.Equal(2, guard.Sweeps);
		Assert.Equal(1, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that the time at which the table is searched again is that of the bucket that is full first, and that a bucket with some tokens left is counted by the tokens it misses: of two buckets, one used once and one used twice, the table is searched again after one interval, and the bucket that is full then is dropped while the other stays.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_OnASaturatedTable_SearchesAgainWhenTheBucketThatMissesTheFewestTokensCanBeFull()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2, refillSeconds: 10, maxKeys: 2);
		Assert.True((await AskAsync(guard, Attempt("edge-1"))).Allowed);
		Assert.Equal(2, await AllowedInARowAsync(guard, Attempt("edge-2")));
		Assert.Equal("ratelimit.saturated", (await AskAsync(guard, Attempt("edge-3"))).ReasonCode);
		clock.Advance(TimeSpan.FromSeconds(10) - TimeSpan.FromTicks(1));

		// Act
		ConnectionGuardDecision oneTickBefore = await AskAsync(guard, Attempt("edge-4"));
		int sweepsBefore = guard.Sweeps;
		clock.Advance(TimeSpan.FromTicks(1));
		ConnectionGuardDecision atTheTime = await AskAsync(guard, Attempt("edge-5"));
		ConnectionGuardDecision kept = await AskAsync(guard, Attempt("edge-2"));

		// Assert
		Assert.Equal("ratelimit.saturated", oneTickBefore.ReasonCode);
		Assert.Equal(1, sweepsBefore);
		Assert.True(atTheTime.Allowed);
		Assert.Equal(2, guard.Sweeps);
		Assert.True(kept.Allowed);
		Assert.Equal(2, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a search that made room does not leave a time behind that is later than the time at which the bucket it made room for can be full: the table is searched again when that new bucket can be full, and it is dropped then.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_AfterASearchThatMadeRoom_SearchesAgainWhenTheNewBucketCanBeFull()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 3, refillSeconds: 10, maxKeys: 2);
		Assert.Equal(3, await AllowedInARowAsync(guard, Attempt("edge-1")));
		Assert.True((await AskAsync(guard, Attempt("edge-2"))).Allowed);
		clock.Advance(TimeSpan.FromSeconds(10));
		Assert.True((await AskAsync(guard, Attempt("edge-3"))).Allowed);
		clock.Advance(TimeSpan.FromSeconds(10));

		// Act
		ConnectionGuardDecision next = await AskAsync(guard, Attempt("edge-4"));

		// Assert
		Assert.True(next.Allowed);
		Assert.Equal(2, guard.Sweeps);
		Assert.Equal(2, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a bucket that is still used up is never dropped to make room, however many new devices are refused around it and up to the last tick before it is full: its device is still refused as exhausted, not given a new bucket.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_OnASaturatedTable_NeverDropsABucketThatIsStillUsedUp()
	{
		// Arrange
		(TokenBucketGuard guard, ManualTimeProvider clock) = await SaturatedAsync();
		for (int device = 3; device < 13; device++)
		{
			_ = await AskAsync(guard, Attempt($"edge-{device}"));
		}

		clock.Advance(_hour - TimeSpan.FromTicks(1));

		// Act
		ConnectionGuardDecision first = await AskAsync(guard, Attempt("edge-1"));
		ConnectionGuardDecision second = await AskAsync(guard, Attempt("edge-2"));

		// Assert
		Assert.Equal("ratelimit.exhausted", first.ReasonCode);
		Assert.Equal("ratelimit.exhausted", second.ReasonCode);
		Assert.Equal(2, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a token that is given back makes the next new device search the table again, because the bucket it went to can be full at once: the new device is let in, and the table was searched twice.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Observe_OnASaturatedTable_MakesTheNextNewDeviceSearchAgain()
	{
		// Arrange
		(TokenBucketGuard guard, _) = await SaturatedAsync();
		Assert.Equal("ratelimit.saturated", (await AskAsync(guard, Attempt("edge-3"))).ReasonCode);
		Assert.Equal(1, guard.Sweeps);

		// Act
		await TellAsync(guard, Attempt("edge-1"), ConnectionAttemptResult.NotAttempted);
		ConnectionGuardDecision next = await AskAsync(guard, Attempt("edge-4"));

		// Assert
		Assert.True(next.Allowed);
		Assert.Equal(2, guard.Sweeps);
		Assert.Equal(2, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a clock that goes back makes the next new device search the table again: a bucket that is counted from the new time can be full sooner than the table last knew.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_AfterTheClockWentBack_MakesTheNextNewDeviceSearchAgain()
	{
		// Arrange
		SettableClock clock = new(frequency: 1000, start: 100_000);
		TokenBucketGuard guard = new(new TokenBucketOptions { Burst = 1, RefillInterval = TimeSpan.FromSeconds(10), MaxKeys = 2 }, clock, rejected: null);
		Assert.True((await AskAsync(guard, Attempt("edge-1"))).Allowed);
		Assert.True((await AskAsync(guard, Attempt("edge-2"))).Allowed);
		Assert.Equal("ratelimit.saturated", (await AskAsync(guard, Attempt("edge-3"))).ReasonCode);
		clock.Set(50_000);
		Assert.Equal("ratelimit.exhausted", (await AskAsync(guard, Attempt("edge-1"))).ReasonCode);
		clock.Set(60_000);

		// Act
		ConnectionGuardDecision next = await AskAsync(guard, Attempt("edge-4"));

		// Assert
		Assert.True(next.Allowed);
		Assert.Equal(2, guard.Sweeps);
	}

	/// <summary>
	/// Verifies that the time at which a bucket can be full does not wrap round when it does not fit in a timestamp: the table is searched once for a run of new devices even when the clock is a few ticks short of the largest timestamp.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheClockIsNearTheLargestTimestamp_StillSearchesTheTableOnce()
	{
		// Arrange
		SettableClock clock = new(frequency: 1000, start: long.MaxValue - 1000);
		TokenBucketGuard guard = new(new TokenBucketOptions { Burst = 2, RefillInterval = TimeSpan.FromSeconds(10), MaxKeys = 1 }, clock, rejected: null);
		Assert.True((await AskAsync(guard, Attempt("edge-1"))).Allowed);

		// Act
		ConnectionGuardDecision first = await AskAsync(guard, Attempt("edge-2"));
		ConnectionGuardDecision second = await AskAsync(guard, Attempt("edge-3"));
		ConnectionGuardDecision third = await AskAsync(guard, Attempt("edge-4"));

		// Assert
		Assert.Equal<string>(["ratelimit.saturated", "ratelimit.saturated", "ratelimit.saturated"], [first.ReasonCode, second.ReasonCode, third.ReasonCode]);
		Assert.Equal(1, guard.Sweeps);
	}
}
