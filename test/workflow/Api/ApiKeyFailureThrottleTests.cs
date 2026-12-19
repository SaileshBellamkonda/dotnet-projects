// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves <see cref="ApiKeyFailureThrottle"/>: the limits per address and per key prefix, the sliding window, the delay, the grouping of IPv6 addresses, the bound on memory and the safety under concurrency.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApiKeyFailureThrottleTests
{
	private static readonly IPAddress AddressA = IPAddress.Parse("203.0.113.1");

	private static readonly IPAddress AddressB = IPAddress.Parse("203.0.113.2");

	private static string Key(int index) => $"wfk_{index:D12}_secret-part-that-is-long-enough";

	private static (ApiKeyFailureThrottle Throttle, ManualTimeProvider Clock) Create(ApiKeyFailureThrottleOptions? options = null)
	{
		ManualTimeProvider clock = new();
		return (new ApiKeyFailureThrottle(options ?? new ApiKeyFailureThrottleOptions(), clock), clock);
	}

	private static void Fail(ApiKeyFailureThrottle throttle, IPAddress? address, int count, int keyStart = 0)
	{
		for (int index = 0; index < count; index++)
		{
			throttle.RecordFailure(address, Key(keyStart + index));
		}
	}

	[Fact]
	public void TenFailuresFromOneAddress_BlockTheNextAttempt_AndNotAnotherAddress()
	{
		(ApiKeyFailureThrottle throttle, _) = Create();

		Fail(throttle, AddressA, 9, keyStart: 100);
		Assert.True(throttle.TryAcquire(AddressA, Key(1000)).Allowed);
		throttle.RecordFailure(AddressA, Key(1000));

		Assert.False(throttle.TryAcquire(AddressA, Key(2000)).Allowed);
		Assert.True(throttle.TryAcquire(AddressB, Key(2000)).Allowed);
	}

	[Fact]
	public void AfterTheWindow_TheAddressIsAllowedAgain()
	{
		(ApiKeyFailureThrottle throttle, ManualTimeProvider clock) = Create();
		Fail(throttle, AddressA, 10, keyStart: 100);

		clock.Advance(TimeSpan.FromSeconds(60));

		Assert.True(throttle.TryAcquire(AddressA, Key(2000)).Allowed);
	}

	[Fact]
	public void TheWindowSlides_FailuresLeaveOneByOne()
	{
		ApiKeyFailureThrottleOptions options = new() { MaxFailuresPerAddress = 2 };
		(ApiKeyFailureThrottle throttle, ManualTimeProvider clock) = Create(options);
		throttle.RecordFailure(AddressA, Key(1));
		clock.Advance(TimeSpan.FromSeconds(50));
		throttle.RecordFailure(AddressA, Key(2));
		Assert.False(throttle.TryAcquire(AddressA, Key(3)).Allowed);

		clock.Advance(TimeSpan.FromSeconds(11));

		Assert.True(throttle.TryAcquire(AddressA, Key(3)).Allowed);
		throttle.RecordFailure(AddressA, Key(3));
		Assert.False(throttle.TryAcquire(AddressA, Key(4)).Allowed);
	}

	[Fact]
	public void RetryAfter_IsTheTimeUntilTheOldestFailureExpires()
	{
		ApiKeyFailureThrottleOptions options = new() { MaxFailuresPerAddress = 2 };
		(ApiKeyFailureThrottle throttle, ManualTimeProvider clock) = Create(options);
		throttle.RecordFailure(AddressA, Key(1));
		clock.Advance(TimeSpan.FromSeconds(20));
		throttle.RecordFailure(AddressA, Key(2));
		clock.Advance(TimeSpan.FromSeconds(10));

		ApiKeyThrottleDecision decision = throttle.TryAcquire(AddressA, Key(3));

		Assert.False(decision.Allowed);
		Assert.Equal(TimeSpan.FromSeconds(30), decision.RetryAfter);
	}

	[Fact]
	public void FiftyFailuresOfOneKeyPrefix_BlockThatPrefixFromOtherAddresses()
	{
		(ApiKeyFailureThrottle throttle, _) = Create();
		for (int index = 0; index < 50; index++)
		{
			IPAddress address = IPAddress.Parse($"198.51.100.{index + 1}");
			throttle.RecordFailure(address, "wfk_samepublicid_" + index.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) + "-rest-of-the-secret");
		}

		Assert.False(throttle.TryAcquire(AddressB, "wfk_samepublicid_9999-another-secret-tail").Allowed);
		Assert.True(throttle.TryAcquire(AddressB, "wfk_otherpublicid_0000-another-secret-tail").Allowed);
	}

	[Fact]
	public void TwoIPv6AddressesOfOneSlash64_ShareABucket_AndTwoSlash64sDoNot()
	{
		ApiKeyFailureThrottleOptions options = new() { MaxFailuresPerAddress = 2 };
		(ApiKeyFailureThrottle throttle, _) = Create(options);
		throttle.RecordFailure(IPAddress.Parse("2001:db8:1:1::1"), Key(1));
		throttle.RecordFailure(IPAddress.Parse("2001:db8:1:1:ffff::2"), Key(2));

		Assert.False(throttle.TryAcquire(IPAddress.Parse("2001:db8:1:1:abcd::9"), Key(3)).Allowed);
		Assert.True(throttle.TryAcquire(IPAddress.Parse("2001:db8:1:2::1"), Key(3)).Allowed);
	}

	[Fact]
	public void ANullAddress_IsOneSharedBucket()
	{
		ApiKeyFailureThrottleOptions options = new() { MaxFailuresPerAddress = 2 };
		(ApiKeyFailureThrottle throttle, _) = Create(options);

		Fail(throttle, null, 2);

		Assert.False(throttle.TryAcquire(null, Key(99)).Allowed);
		Assert.True(throttle.TryAcquire(AddressA, Key(99)).Allowed);
	}

	[Fact]
	public void MoreDistinctAddressesThanTheBound_NeverHoldMoreBucketsThanTheBound()
	{
		ApiKeyFailureThrottleOptions options = new() { MaxTrackedEntries = 100 };
		(ApiKeyFailureThrottle throttle, ManualTimeProvider clock) = Create(options);

		for (int index = 0; index <= 100; index++)
		{
			throttle.RecordFailure(IPAddress.Parse($"10.0.{index / 250}.{index % 250}"), Key(index));
			clock.Advance(TimeSpan.FromMilliseconds(1));
			Assert.True(throttle.TrackedCount <= 100);
		}

		Assert.True(throttle.TrackedCount > 0);
	}

	[Fact]
	public void WhenFull_ExpiredBucketsAreDroppedBeforeLiveOnes()
	{
		ApiKeyFailureThrottleOptions options = new() { MaxTrackedEntries = 10, MaxFailuresPerAddress = 1 };
		(ApiKeyFailureThrottle throttle, ManualTimeProvider clock) = Create(options);
		for (int index = 0; index < 4; index++)
		{
			throttle.RecordFailure(IPAddress.Parse($"10.1.0.{index}"), Key(index));
		}

		Assert.Equal(8, throttle.TrackedCount);
		clock.Advance(TimeSpan.FromMinutes(2));
		IPAddress live = IPAddress.Parse("10.2.0.1");
		throttle.RecordFailure(live, Key(100));
		throttle.RecordFailure(IPAddress.Parse("10.2.0.2"), Key(101));

		Assert.Equal(4, throttle.TrackedCount);
		Assert.False(throttle.TryAcquire(live, Key(200)).Allowed);
	}

	[Fact]
	public void WhenDisabled_NeverBlocksAndTracksNothing()
	{
		ApiKeyFailureThrottleOptions options = new() { Enabled = false };
		(ApiKeyFailureThrottle throttle, _) = Create(options);

		Fail(throttle, AddressA, 500);

		Assert.True(throttle.TryAcquire(AddressA, Key(1)).Allowed);
		Assert.Equal(0, throttle.TrackedCount);
	}

	[Fact]
	public void UnderParallelFailures_DoesNotThrow_AndStaysWithinTheBound()
	{
		ApiKeyFailureThrottleOptions options = new() { MaxTrackedEntries = 50 };
		(ApiKeyFailureThrottle throttle, _) = Create(options);

		_ = Parallel.For(0, 1000, index =>
		{
			IPAddress address = IPAddress.Parse($"172.16.{index / 250}.{index % 250}");
			throttle.RecordFailure(address, Key(index));
			_ = throttle.TryAcquire(address, Key(index));
		});

		Assert.True(throttle.TrackedCount <= 50);
	}

	[Fact]
	public void AKeyShorterThanThePrefixLength_UsesTheWholeKey()
	{
		ApiKeyFailureThrottleOptions options = new() { MaxFailuresPerKeyPrefix = 2 };
		(ApiKeyFailureThrottle throttle, _) = Create(options);

		throttle.RecordFailure(AddressA, "short");
		throttle.RecordFailure(AddressB, "short");

		Assert.False(throttle.TryAcquire(IPAddress.Parse("203.0.113.9"), "short").Allowed);
		Assert.True(throttle.TryAcquire(IPAddress.Parse("203.0.113.9"), "shorter").Allowed);
	}

	[Fact]
	public void Constructor_WithoutOptionsOrClock_Throws()
	{
		_ = Assert.Throws<ArgumentNullException>(static () => new ApiKeyFailureThrottle(null!, TimeProvider.System));
		_ = Assert.Throws<ArgumentNullException>(static () => new ApiKeyFailureThrottle(new ApiKeyFailureThrottleOptions(), null!));
	}

	[Fact]
	public void Options_HaveTheDocumentedDefaults()
	{
		ApiKeyFailureThrottleOptions options = new();

		Assert.True(options.Enabled);
		Assert.Equal(10, options.MaxFailuresPerAddress);
		Assert.Equal(50, options.MaxFailuresPerKeyPrefix);
		Assert.Equal(TimeSpan.FromMinutes(1), options.Window);
		Assert.Equal(16, options.KeyPrefixLength);
		Assert.Equal(10000, options.MaxTrackedEntries);
		Assert.NotNull(new WorkflowApiAuthenticationOptions().ApiKeyFailureThrottle);
	}
}
