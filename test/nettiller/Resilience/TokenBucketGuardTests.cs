// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;
using static GoldBull.NetTiller.Resilience.TokenBucketFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the token bucket guard over a fake clock: the burst, the refusal and its reason code, the refill and what it keeps of a partial interval, the tokens that an attempt that was never made gives back, the keys that tell devices, sites and credential
/// domains apart, the bounded table, and the refusal of an attempt when the guard fails. No test waits for a real clock.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenBucketGuardTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a device with no history may make as many attempts as the burst, each allowed with the reason code of an allowance, and that the next one is refused as busy with the reason code of an empty bucket.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForAFreshDevice_AllowsTheBurstAndThenRefusesAsBusy()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 3);
		ConnectionAttempt attempt = Attempt();

		// Act
		ConnectionGuardDecision first = await AskAsync(guard, attempt);
		ConnectionGuardDecision second = await AskAsync(guard, attempt);
		ConnectionGuardDecision third = await AskAsync(guard, attempt);
		ConnectionGuardDecision fourth = await AskAsync(guard, attempt);

		// Assert
		Assert.All([first, second, third], static decision => Assert.True(decision.Allowed));
		Assert.All([first, second, third], static decision => Assert.Equal("guard.allowed", decision.ReasonCode));
		Assert.False(fourth.Allowed);
		Assert.Equal("ratelimit.exhausted", fourth.ReasonCode);
		Assert.Equal(ConnectionRefusal.Busy, fourth.Refusal);
	}

	/// <summary>
	/// Verifies that the repeats of the connect retry use a token each: the attempts of one call are one token apiece, whatever their number.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForTheRepeatsOfOneCall_TakesATokenForEveryAttempt()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 3);

		// Act
		bool first = (await AskAsync(guard, Attempt(number: 1))).Allowed;
		bool second = (await AskAsync(guard, Attempt(number: 2))).Allowed;
		bool third = (await AskAsync(guard, Attempt(number: 3))).Allowed;
		bool fourth = (await AskAsync(guard, Attempt(number: 4))).Allowed;

		// Assert
		Assert.Equal<bool>([true, true, true, false], [first, second, third, fourth]);
	}

	/// <summary>
	/// Verifies that one attempt comes back each time the refill interval has passed, and not before: one tick short of the interval the bucket is still empty, at the interval it holds one attempt, and a second interval makes one more.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_AfterTheRefillInterval_AllowsOneAttemptForEachInterval()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 3, refillSeconds: 10);
		ConnectionAttempt attempt = Attempt();
		Assert.Equal(3, await AllowedInARowAsync(guard, attempt));

		// Act
		clock.Advance(TimeSpan.FromSeconds(10) - TimeSpan.FromTicks(1));
		bool shortOfTheInterval = (await AskAsync(guard, attempt)).Allowed;
		clock.Advance(TimeSpan.FromTicks(1));
		bool atTheInterval = (await AskAsync(guard, attempt)).Allowed;
		bool againAtOnce = (await AskAsync(guard, attempt)).Allowed;
		clock.Advance(TimeSpan.FromSeconds(20));
		int afterTwoIntervals = await AllowedInARowAsync(guard, attempt);

		// Assert
		Assert.False(shortOfTheInterval);
		Assert.True(atTheInterval);
		Assert.False(againAtOnce);
		Assert.Equal(2, afterTwoIntervals);
	}

	/// <summary>
	/// Verifies that the allowance never grows above the burst, however long the device was idle.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_AfterALongIdleTime_RefillsOnlyUpToTheBurst()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 3, refillSeconds: 10);
		ConnectionAttempt attempt = Attempt();
		Assert.Equal(3, await AllowedInARowAsync(guard, attempt));

		// Act
		clock.Advance(TimeSpan.FromHours(24));
		int allowed = await AllowedInARowAsync(guard, attempt);

		// Assert
		Assert.Equal(3, allowed);
	}

	/// <summary>
	/// Verifies that a part of an interval that has passed is kept: after fifteen seconds of a ten second interval one attempt is back and the five seconds that are left count towards the next one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_AfterAPartOfAnInterval_KeepsTheRemainderTowardsTheNextAttempt()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 3, refillSeconds: 10);
		ConnectionAttempt attempt = Attempt();
		Assert.Equal(3, await AllowedInARowAsync(guard, attempt));

		// Act
		clock.Advance(TimeSpan.FromSeconds(15));
		bool atFifteen = (await AskAsync(guard, attempt)).Allowed;
		bool secondAtFifteen = (await AskAsync(guard, attempt)).Allowed;
		clock.Advance(TimeSpan.FromSeconds(5));
		bool atTwenty = (await AskAsync(guard, attempt)).Allowed;
		bool secondAtTwenty = (await AskAsync(guard, attempt)).Allowed;

		// Assert
		Assert.Equal<bool>([true, false, true, false], [atFifteen, secondAtFifteen, atTwenty, secondAtTwenty]);
	}

	/// <summary>
	/// Verifies that the allowance is not earned while the bucket is full: a bucket that was full for a while starts to refill when its first attempt is taken, not when it was last used, so the attempt that comes back arrives one whole interval after it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_AfterABucketWasFullForAWhile_StartsTheRefillAtTheNextAttempt()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2, refillSeconds: 10);
		ConnectionAttempt attempt = Attempt();
		Assert.Equal(2, await AllowedInARowAsync(guard, attempt));
		clock.Advance(TimeSpan.FromSeconds(25));

		// Act
		int atTwentyFive = await AllowedInARowAsync(guard, attempt);
		clock.Advance(TimeSpan.FromSeconds(9));
		bool nineSecondsLater = (await AskAsync(guard, attempt)).Allowed;
		clock.Advance(TimeSpan.FromSeconds(1));
		bool tenSecondsLater = (await AskAsync(guard, attempt)).Allowed;

		// Assert
		Assert.Equal(2, atTwentyFive);
		Assert.False(nineSecondsLater);
		Assert.True(tenSecondsLater);
	}

	/// <summary>
	/// Verifies that a device whose first question comes late starts with a full bucket whose refill is timed from that question, not from the start of the clock: the burst is allowed and no more.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForADeviceThatAsksForTheFirstTimeLate_AllowsTheBurstAndNoMore()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 3, refillSeconds: 10);
		clock.Advance(TimeSpan.FromHours(1));

		// Act
		int allowed = await AllowedInARowAsync(guard, Attempt());

		// Assert
		Assert.Equal(3, allowed);
	}

	/// <summary>
	/// Verifies that a device does not use the tokens of another: one that has used its burst is refused while another with no history is allowed, and the first is still refused after that.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForTwoDevices_KeepsABucketForEach()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		Assert.Equal(2, await AllowedInARowAsync(guard, Attempt("edge-1")));

		// Act
		bool other = (await AskAsync(guard, Attempt("edge-2"))).Allowed;
		bool first = (await AskAsync(guard, Attempt("edge-1"))).Allowed;

		// Assert
		Assert.True(other);
		Assert.False(first);
	}

	/// <summary>
	/// Verifies that a device is the same device whatever the case of its identity, so a caller cannot get a new bucket by changing the case of a host name.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForTheSameDeviceInAnotherCase_UsesTheSameBucket()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		Assert.Equal(2, await AllowedInARowAsync(guard, Attempt("Edge-1.Example.Net")));

		// Act
		bool allowed = (await AskAsync(guard, Attempt("edge-1.example.net"))).Allowed;

		// Assert
		Assert.False(allowed);
	}

	/// <summary>
	/// Verifies that one device reached through different credential domains has a bucket in each, and that the default domain is a domain of its own; the name of a domain is compared exactly.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForOneDeviceInDifferentCredentialDomains_KeepsABucketForEach()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		Assert.Equal(2, await AllowedInARowAsync(guard, Attempt(domain: "lab")));

		// Act
		bool sameDomain = (await AskAsync(guard, Attempt(domain: "lab"))).Allowed;
		bool defaultDomain = (await AskAsync(guard, Attempt(domain: null))).Allowed;
		bool otherDomain = (await AskAsync(guard, Attempt(domain: "prod"))).Allowed;
		bool otherCase = (await AskAsync(guard, Attempt(domain: "LAB"))).Allowed;

		// Assert
		Assert.Equal<bool>([false, true, true, true], [sameDomain, defaultDomain, otherDomain, otherCase]);
	}

	/// <summary>
	/// Verifies that a device with the same identity at two sites has a bucket at each, that the site is compared without regard to case, and that a site of nothing (no text, or none) is the same as no site.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForOneIdentityAtDifferentSites_KeepsABucketForEach()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2, siteOf: static context => context.Host switch
		{
			"10.1.0.1" => "ams",
			"10.2.0.1" => "lon",
			"10.3.0.1" => "AMS",
			"10.4.0.1" => string.Empty,
			_ => null,
		});
		Assert.Equal(2, await AllowedInARowAsync(guard, Attempt(host: "10.1.0.1")));

		// Act
		bool sameSite = (await AskAsync(guard, Attempt(host: "10.1.0.1"))).Allowed;
		bool otherSite = (await AskAsync(guard, Attempt(host: "10.2.0.1"))).Allowed;
		bool siteInAnotherCase = (await AskAsync(guard, Attempt(host: "10.3.0.1"))).Allowed;
		int emptySite = await AllowedInARowAsync(guard, Attempt(host: "10.4.0.1"));
		bool noSite = (await AskAsync(guard, Attempt(host: "10.5.0.1"))).Allowed;

		// Assert
		Assert.Equal<bool>([false, true, false], [sameSite, otherSite, siteInAnotherCase]);
		Assert.Equal(2, emptySite);
		Assert.False(noSite);
	}

	/// <summary>
	/// Verifies that two devices of one site do not share a bucket: a bucket limits one device and not the site as a whole.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForTwoDevicesOfOneSite_DoesNotLimitTheSiteAsAWhole()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2, siteOf: static _ => "ams");

		// Act
		int first = await AllowedInARowAsync(guard, Attempt("edge-1"));
		int second = await AllowedInARowAsync(guard, Attempt("edge-2"));

		// Assert
		Assert.Equal(2, first);
		Assert.Equal(2, second);
	}

	/// <summary>
	/// Verifies that an attempt that a later guard refused gives its token back, once, and that the device can then make the attempt it would have been refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Observe_ForAnAttemptThatWasNeverMade_GivesTheTokenBack()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		ConnectionAttempt attempt = Attempt();
		Assert.Equal(2, await AllowedInARowAsync(guard, attempt));

		// Act
		await TellAsync(guard, attempt, ConnectionAttemptResult.NotAttempted);
		int allowed = await AllowedInARowAsync(guard, attempt);

		// Assert
		Assert.Equal(1, allowed);
	}

	/// <summary>
	/// Verifies that an attempt that connected, failed or was canceled keeps its token, because the device may have been contacted.
	/// </summary>
	/// <param name="result">How the attempt ended.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ConnectionAttemptResult.Connected)]
	[InlineData(ConnectionAttemptResult.Failed)]
	[InlineData(ConnectionAttemptResult.Cancelled)]
	public async Task Observe_ForAnAttemptThatMayHaveReachedTheDevice_KeepsTheToken(ConnectionAttemptResult result)
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		ConnectionAttempt attempt = Attempt();
		Assert.Equal(2, await AllowedInARowAsync(guard, attempt));

		// Act
		await TellAsync(guard, attempt, result);
		bool allowed = (await AskAsync(guard, attempt)).Allowed;

		// Assert
		Assert.False(allowed);
	}

	/// <summary>
	/// Verifies that a token that is given back never lifts a bucket above its burst: repeated returns to a bucket that is not empty leave it with the burst and no more.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Observe_ForAnAttemptThatWasNeverMade_NeverRaisesABucketAboveTheBurst()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		ConnectionAttempt attempt = Attempt();
		Assert.True((await AskAsync(guard, attempt)).Allowed);

		// Act
		await TellAsync(guard, attempt, ConnectionAttemptResult.NotAttempted);
		await TellAsync(guard, attempt, ConnectionAttemptResult.NotAttempted);
		await TellAsync(guard, attempt, ConnectionAttemptResult.NotAttempted);
		int allowed = await AllowedInARowAsync(guard, attempt);

		// Assert
		Assert.Equal(2, allowed);
	}

	/// <summary>
	/// Verifies that telling the guard about an attempt for a device that has no bucket (it was dropped, or never made) creates nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Observe_ForADeviceWithoutABucket_CreatesNoBucket()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock);

		// Act
		await TellAsync(guard, Attempt(), ConnectionAttemptResult.NotAttempted);

		// Assert
		Assert.Equal(0, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a function that finds the site and throws does not make the guard throw while it learns: the guard has nothing to give back and says nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Observe_WhenTheSiteCannotBeFound_DoesNotThrow()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, siteOf: static _ => throw new InvalidOperationException("site lookup broke"));

		// Act
		Exception? failure = await Record.ExceptionAsync(async () => await TellAsync(guard, Attempt(), ConnectionAttemptResult.NotAttempted));

		// Assert
		Assert.Null(failure);
	}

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
