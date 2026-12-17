// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;
using static GoldBull.NetTiller.Resilience.TokenBucketFixtures;

namespace GoldBull.NetTiller.Resilience;

public sealed partial class TokenBucketGuardTests
{
	/// <summary>
	/// Verifies that a function that finds the site and throws makes the guard refuse the attempt (it fails closed) with the reason code of a failure and fixed text, that the refusal is of the busy kind and shows nothing of what went wrong, and that no bucket is made.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheSiteCannotBeFound_RefusesTheAttemptAsBusyWithTheFailureCode()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, siteOf: static _ => throw new InvalidOperationException("secret-site-lookup edge-1 hunter2"));

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal("ratelimit.failed", decision.ReasonCode);
		Assert.Equal(ConnectionRefusal.Busy, decision.Refusal);
		Assert.Equal(0, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a function that finds the site and ends with a cancellation is an internal failure and not the cancellation of the caller (the function is not given the token of the caller, which is checked before it runs): the guard fails closed with the
	/// same fixed reason code, counts the refusal once and makes no bucket.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheSiteLookupEndsWithACancellation_RefusesTheAttemptLikeAnyOtherFailure()
	{
		// Arrange
		using RejectionCapture capture = new();
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, siteOf: static _ => throw new OperationCanceledException(), rejected: capture.Counter);

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal("ratelimit.failed", decision.ReasonCode);
		Assert.Equal(ConnectionRefusal.Busy, decision.Refusal);
		Assert.Equal(1, capture.Count);
		Assert.Equal(0, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a caller that has already canceled gets the cancellation, and that the question takes no token.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WithACanceledToken_ThrowsTheCancellationAndTakesNoToken()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		ConnectionAttempt attempt = Attempt();
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act
		Exception? failure = await Record.ExceptionAsync(async () => await guard.EvaluateAsync(attempt, canceled.Token));
		int allowed = await AllowedInARowAsync(guard, attempt);

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(failure);
		Assert.Equal(2, allowed);
		Assert.Equal(1, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that the table is bounded: when every bucket is in use, a device that has none is refused with the reason code of a full table, the buckets that exist keep judging their devices, and the table does not grow past its limit however many devices ask.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenEveryBucketIsInUse_RefusesANewDeviceAndKeepsTheTableAtItsLimit()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 1, refillSeconds: 3600, maxKeys: 2);
		Assert.True((await AskAsync(guard, Attempt("edge-1"))).Allowed);
		Assert.True((await AskAsync(guard, Attempt("edge-2"))).Allowed);

		// Act
		ConnectionGuardDecision newcomer = await AskAsync(guard, Attempt("edge-3"));
		ConnectionGuardDecision known = await AskAsync(guard, Attempt("edge-1"));
		for (int device = 4; device < 200; device++)
		{
			_ = await AskAsync(guard, Attempt($"edge-{device}"));
		}

		// Assert
		Assert.False(newcomer.Allowed);
		Assert.Equal("ratelimit.saturated", newcomer.ReasonCode);
		Assert.Equal(ConnectionRefusal.Busy, newcomer.Refusal);
		Assert.False(known.Allowed);
		Assert.Equal("ratelimit.exhausted", known.ReasonCode);
		Assert.Equal(2, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a bucket that is full again is dropped to make room: a device that has no bucket is allowed when the table is full of buckets that have refilled, and the table holds only the new one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheTableIsFullOfBucketsThatHaveRefilled_DropsThemAndAdmitsTheNewDevice()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2, refillSeconds: 10, maxKeys: 3);
		Assert.True((await AskAsync(guard, Attempt("edge-1"))).Allowed);
		Assert.True((await AskAsync(guard, Attempt("edge-2"))).Allowed);
		Assert.True((await AskAsync(guard, Attempt("edge-3"))).Allowed);
		clock.Advance(TimeSpan.FromSeconds(10));

		// Act
		ConnectionGuardDecision newcomer = await AskAsync(guard, Attempt("edge-4"));

		// Assert
		Assert.True(newcomer.Allowed);
		Assert.Equal(1, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that only the buckets that are full again are dropped: a bucket that is still in use stays, so a device cannot get a full bucket by making the table fill up.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheTableIsFull_KeepsTheBucketsThatAreStillInUse()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 1, refillSeconds: 10, maxKeys: 2);
		Assert.True((await AskAsync(guard, Attempt("edge-1"))).Allowed);
		clock.Advance(TimeSpan.FromSeconds(10));
		Assert.True((await AskAsync(guard, Attempt("edge-2"))).Allowed);

		// Act
		ConnectionGuardDecision newcomer = await AskAsync(guard, Attempt("edge-3"));
		ConnectionGuardDecision dropped = await AskAsync(guard, Attempt("edge-1"));
		ConnectionGuardDecision kept = await AskAsync(guard, Attempt("edge-2"));

		// Assert
		Assert.True(newcomer.Allowed);
		Assert.Equal(2, guard.TrackedKeys);
		Assert.False(dropped.Allowed);
		Assert.Equal("ratelimit.saturated", dropped.ReasonCode);
		Assert.False(kept.Allowed);
		Assert.Equal("ratelimit.exhausted", kept.ReasonCode);
	}

	/// <summary>
	/// Verifies that a refused attempt is counted once with no tag, whichever reason code it carries, and that an allowed attempt is not counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenItRefuses_CountsEachRefusalOnceWithoutATag()
	{
		// Arrange
		using RejectionCapture capture = new();
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 1, refillSeconds: 3600, maxKeys: 1, siteOf: static context => context.Host == "10.9.9.9" ? throw new InvalidOperationException("broken") : null, rejected: capture.Counter);

		// Act
		bool allowed = (await AskAsync(guard, Attempt("edge-1"))).Allowed;
		int afterTheAllowance = capture.Count;
		string exhausted = (await AskAsync(guard, Attempt("edge-1"))).ReasonCode;
		string saturated = (await AskAsync(guard, Attempt("edge-2"))).ReasonCode;
		string failed = (await AskAsync(guard, Attempt("edge-1", host: "10.9.9.9"))).ReasonCode;

		// Assert
		Assert.True(allowed);
		Assert.Equal(0, afterTheAllowance);
		Assert.Equal<string>(["ratelimit.exhausted", "ratelimit.saturated", "ratelimit.failed"], [exhausted, saturated, failed]);
		Assert.Equal(3, capture.Count);
		Assert.Equal(3, capture.Total);
		Assert.Equal(0, capture.MostTags);
	}

	/// <summary>
	/// Verifies that a guard with no counter refuses without one: the counter is optional.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WithoutACounter_StillRefuses()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 1, rejected: null);
		Assert.True((await AskAsync(guard, Attempt())).Allowed);

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.Equal("ratelimit.exhausted", decision.ReasonCode);
	}

	/// <summary>
	/// Verifies that a clock that ticks less often than the refill interval does not break the arithmetic: the interval counts as one tick at least, so a tick of the clock brings one attempt back and nothing divides by zero.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WithAClockThatTicksLessOftenThanTheInterval_CountsTheIntervalAsOneTick()
	{
		// Arrange
		SettableClock clock = new(frequency: 1);
		TokenBucketGuard guard = new(new TokenBucketOptions { Burst = 1, RefillInterval = TimeSpan.FromMilliseconds(1) }, clock, rejected: null);
		ConnectionAttempt attempt = Attempt();
		Assert.True((await AskAsync(guard, attempt)).Allowed);
		Assert.False((await AskAsync(guard, attempt)).Allowed);

		// Act
		clock.Advance(1);
		ConnectionGuardDecision afterATick = await AskAsync(guard, attempt);

		// Assert
		Assert.True(afterATick.Allowed);
		Assert.Equal("guard.allowed", afterATick.ReasonCode);
	}

	/// <summary>
	/// Verifies that a site of white space only is no site: the device has one bucket whether the function answers nothing, an empty text or white space.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForASiteOfWhiteSpaceOnly_UsesTheBucketOfADeviceWithoutASite()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2, siteOf: static context => context.Host switch
		{
			"10.9.0.1" => "   ",
			"10.9.0.2" => "\t",
			_ => null,
		});
		Assert.Equal(2, await AllowedInARowAsync(guard, Attempt(host: "10.0.0.1")));

		// Act
		bool spaces = (await AskAsync(guard, Attempt(host: "10.9.0.1"))).Allowed;
		bool tab = (await AskAsync(guard, Attempt(host: "10.9.0.2"))).Allowed;

		// Assert
		Assert.False(spaces);
		Assert.False(tab);
		Assert.Equal(1, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a process that is out of memory is not turned into a refusal: the function that finds the site throws it and the question, and the report of an attempt that was never made, end with it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test checks that the guard does not catch this exception type.")]
	public async Task Methods_WhenTheSiteLookupRunsOutOfMemory_DoNotHideIt()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, siteOf: static _ => throw new OutOfMemoryException());

		// Act and Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await guard.EvaluateAsync(Attempt(), Ct));
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await guard.ObserveAsync(Attempt(), new ConnectionAttemptOutcome { Result = ConnectionAttemptResult.NotAttempted }));
	}

	/// <summary>
	/// Verifies that the guard refuses missing options and a missing clock, naming them.
	/// </summary>
	[Fact]
	public void Constructor_WithMissingArguments_Throws()
	{
		// Arrange
		ManualTimeProvider clock = new();

		// Act
		ArgumentNullException options = Assert.Throws<ArgumentNullException>(() => new TokenBucketGuard(null!, clock, rejected: null));
		ArgumentNullException time = Assert.Throws<ArgumentNullException>(() => new TokenBucketGuard(new TokenBucketOptions(), null!, rejected: null));

		// Assert
		Assert.Equal("options", options.ParamName);
		Assert.Equal("time", time.ParamName);
	}

	/// <summary>
	/// Verifies that the guard refuses missing arguments, naming them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Methods_WithMissingArguments_Throw()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock);

		// Act
		ArgumentNullException evaluate = await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.EvaluateAsync(null!, Ct));
		ArgumentNullException observeAttempt = await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(null!, new ConnectionAttemptOutcome { Result = ConnectionAttemptResult.Connected }));
		ArgumentNullException observeOutcome = await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(Attempt(), null!));

		// Assert
		Assert.Equal("attempt", evaluate.ParamName);
		Assert.Equal("attempt", observeAttempt.ParamName);
		Assert.Equal("outcome", observeOutcome.ParamName);
	}
}
