// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.InMemory;

/// <summary>
/// Tests of what is particular to <see cref="InMemoryLeaseStore"/>, beyond the lease store contract: the hint when to ask again, the time-to-live that the store keeps for itself, the sweep of lapsed keys, the clock, and the
/// refusal of an invalid claim.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryLeaseStoreTests
{
	private const string KEY = "SW01.EXAMPLE:22";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceLeaseClaim Claim(string key = KEY, int capacity = 1, TimeSpan? ttl = null) => new() { Key = key, Capacity = capacity, Ttl = ttl ?? TimeSpan.FromSeconds(30) };

	/// <summary>
	/// Verifies that a busy answer says when the earliest grant of the key lapses, and that the hint shrinks as time passes.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TryAcquireAsync_WhenBusy_SaysWhenTheEarliestGrantLapses()
	{
		// Arrange
		ManualTimeProvider clock = new();
		InMemoryLeaseStore store = new(clock);
		_ = await store.TryAcquireAsync(Claim(capacity: 2, ttl: TimeSpan.FromSeconds(30)), Ct);
		clock.Advance(TimeSpan.FromSeconds(10));
		_ = await store.TryAcquireAsync(Claim(capacity: 2, ttl: TimeSpan.FromSeconds(30)), Ct);

		// Act
		DeviceLeaseAcquisition first = await store.TryAcquireAsync(Claim(capacity: 2), Ct);
		clock.Advance(TimeSpan.FromSeconds(5));
		DeviceLeaseAcquisition later = await store.TryAcquireAsync(Claim(capacity: 2), Ct);

		// Assert
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, first.Status);
		Assert.Null(first.Grant);
		Assert.Equal(TimeSpan.FromSeconds(20), first.RetryAfter);
		Assert.Equal(TimeSpan.FromSeconds(15), later.RetryAfter);
	}

	/// <summary>
	/// Verifies that a granted answer carries a grant for the claim and no hint.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TryAcquireAsync_WhenGranted_ReturnsTheGrantAndNoHint()
	{
		// Arrange
		InMemoryLeaseStore store = new(new ManualTimeProvider());

		// Act
		DeviceLeaseAcquisition answer = await store.TryAcquireAsync(Claim(capacity: 3) with { Slots = 2 }, Ct);

		// Assert
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, answer.Status);
		Assert.Null(answer.RetryAfter);
		DeviceLeaseGrant grant = Assert.IsType<DeviceLeaseGrant>(answer.Grant);
		Assert.Equal(new DeviceLeaseGrant { Key = KEY, Slots = 2, FenceToken = grant.FenceToken, Ttl = TimeSpan.FromSeconds(30) }, grant);
	}

	/// <summary>
	/// Verifies that the store renews a grant by the time-to-live it holds for it, not by the one the caller passes in the grant it hands back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RenewAsync_UsesTheTtlTheStoreHolds_NotTheOneOfTheGrantItIsGiven()
	{
		// Arrange
		ManualTimeProvider clock = new();
		InMemoryLeaseStore store = new(clock);
		DeviceLeaseGrant grant = (await store.TryAcquireAsync(Claim(), Ct)).Grant!;
		DeviceLeaseGrant forged = grant with { Ttl = TimeSpan.FromDays(1) };

		// Act
		clock.Advance(TimeSpan.FromSeconds(10));
		bool renewed = await store.RenewAsync(forged, Ct);
		clock.Advance(TimeSpan.FromSeconds(31));

		// Assert
		Assert.True(renewed);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, (await store.TryAcquireAsync(Claim(), Ct)).Status);
	}

	/// <summary>
	/// Verifies that a time-to-live too long to add to the clock does not overflow: the grant stays held, however far the clock goes.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TryAcquireAsync_WithTheLongestTtl_DoesNotOverflow()
	{
		// Arrange
		ManualTimeProvider clock = new();
		InMemoryLeaseStore store = new(clock);
		DeviceLeaseGrant grant = (await store.TryAcquireAsync(Claim(ttl: TimeSpan.MaxValue), Ct)).Grant!;

		// Act
		clock.Advance(TimeSpan.FromDays(3650));

		// Assert
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, (await store.TryAcquireAsync(Claim(), Ct)).Status);
		Assert.True(await store.RenewAsync(grant, Ct));
	}

	/// <summary>
	/// Verifies that the store drops the keys whose grants all lapsed, even when nobody asks about them again, so the table cannot grow without bound.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Store_DropsTheKeysWhoseGrantsLapsed_WhenTheStoreIsUsedAgain()
	{
		// Arrange
		ManualTimeProvider clock = new();
		InMemoryLeaseStore store = new(clock);
		for (int device = 0; device < 100; device++)
		{
			_ = await store.TryAcquireAsync(Claim($"DEVICE-{device}:22"), Ct);
		}

		Assert.Equal(100, store.TrackedKeyCount);

		// Act
		clock.Advance(TimeSpan.FromMinutes(5));
		_ = await store.TryAcquireAsync(Claim("LAST:22"), Ct);

		// Assert
		Assert.Equal(1, store.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a key whose grants were all released leaves the table at once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Release_OfTheLastGrant_RemovesTheKey()
	{
		// Arrange
		InMemoryLeaseStore store = new(new ManualTimeProvider());
		DeviceLeaseGrant grant = (await store.TryAcquireAsync(Claim(), Ct)).Grant!;
		Assert.Equal(1, store.TrackedKeyCount);

		// Act
		await store.ReleaseAsync(grant, Ct);

		// Assert
		Assert.Equal(0, store.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a store built without a clock keeps time on the real clock, without waiting for it: the time until the earliest grant lapses is counted in real time from the term of the claim, and the store works as it
	/// does on a fake clock. Real-time expiry is covered by the contract suite that runs against the real clock.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Constructor_WithoutAClock_KeepsTimeOnTheRealClock()
	{
		// Arrange
		InMemoryLeaseStore store = new();
		TimeSpan ttl = TimeSpan.FromMinutes(10);
		DeviceLeaseGrant grant = (await store.TryAcquireAsync(Claim(ttl: ttl), Ct)).Grant!;

		// Act
		DeviceLeaseAcquisition busy = await store.TryAcquireAsync(Claim(), Ct);
		bool renewed = await store.RenewAsync(grant, Ct);
		await store.ReleaseAsync(grant, Ct);
		DeviceLeaseAcquisition after = await store.TryAcquireAsync(Claim(), Ct);

		// Assert
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, busy.Status);
		Assert.InRange(busy.RetryAfter!.Value, TimeSpan.FromMinutes(9), ttl);
		Assert.True(renewed);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, after.Status);
	}

	/// <summary>
	/// Verifies that the refusal of an invalid claim has fixed text that names every problem at once, joined by a single space, and never the value of the key, and that the parameter is the claim.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TryAcquireAsync_WithAnInvalidClaim_ThrowsFixedTextThatNamesTheMemberOnly()
	{
		// Arrange
		InMemoryLeaseStore store = new(new ManualTimeProvider());

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(async () => await store.TryAcquireAsync(Claim("secret-device-name:22", capacity: 0) with { Ttl = TimeSpan.Zero }, Ct));

		// Assert
		Assert.Equal("claim", failure.ParamName);
		Assert.Equal("The lease claim is invalid: Capacity: must be at least 1. Ttl: must be positive. (Parameter 'claim')", failure.Message);
		Assert.DoesNotContain("secret-device-name", failure.Message, StringComparison.Ordinal);
	}
}
