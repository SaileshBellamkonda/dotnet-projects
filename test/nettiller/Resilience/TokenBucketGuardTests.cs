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
public sealed partial class TokenBucketGuardTests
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
}
