// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of how <see cref="StoreBackedDeviceLeaseCoordinator"/> deals with what a store answers: a grant it cannot use, an answer that comes after the claim was abandoned or the coordinator was disposed, the local limit when the store
/// fails, a request that waits without a limit, and a release that runs out of time. Everything runs on a fake clock, except the one test of a coordinator that is given no clock, which waits out 50 milliseconds on the system clock.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StoreBackedDeviceLeaseCoordinatorStoreAnswerTests : IDisposable
{
	private const string DEVICE = "Sw01.Example:22";

	private const string CANONICAL = "SW01.EXAMPLE:22";

	private const string STORE_UNAVAILABLE_TEXT = "The lease store could not be reached, so no lease was granted.";

	private const string LATE_CLAIM_FAULT = "store-answer-test: the abandoned claim failed too late";

	private static readonly TimeSpan _ttl = TimeSpan.FromSeconds(30);

	// The safety net of a wait for something that another thread does: it only keeps a broken test from hanging, it is never the thing a test waits on.
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _clock = new();

	private readonly SimpleLeaseStore _memory;

	private readonly FaultableLeaseStore _store;

	private readonly CapturingLogger _logger = new();

	private readonly StoreBackedDeviceLeaseCoordinator _coordinator;

	/// <summary>Initializes a new instance of the <see cref="StoreBackedDeviceLeaseCoordinatorStoreAnswerTests"/> class.</summary>
	public StoreBackedDeviceLeaseCoordinatorStoreAnswerTests()
	{
		_memory = new SimpleLeaseStore(_clock);
		_store = new FaultableLeaseStore(_memory);
		_coordinator = new StoreBackedDeviceLeaseCoordinator(_store, _clock, _logger);
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _coordinator.Dispose();

	private static DeviceLeaseRequest Request(TimeSpan? wait = null, DeviceLeaseFailurePolicy policy = DeviceLeaseFailurePolicy.FailClosed) => new()
	{
		Key = DEVICE,
		Capacity = 1,
		Slots = 1,
		WaitTimeout = wait ?? TimeSpan.Zero,
		Ttl = _ttl,
		FailurePolicy = policy,
	};

	private static DeviceLeaseClaim Claim() => new() { Key = CANONICAL, Capacity = 1, Ttl = _ttl };

	private async Task<DeviceLeaseGrant> TakeGrantDirectlyAsync() => (await _memory.TryAcquireAsync(Claim(), Ct)).Grant!;

	/// <summary>Starts a request that waits ten seconds for a store call that never returns, and ends it by running the clock to its limit, so the claim is abandoned. The hold is left in place for the caller to complete.</summary>
	private async Task<TaskCompletionSource<DeviceLeaseAcquisition>> AbandonAClaimAsync()
	{
		TaskCompletionSource<DeviceLeaseAcquisition> answer = new();
		_store.AcquireHold = answer;
		Task<DeviceLease> pending = _coordinator.AcquireAsync(Request(TimeSpan.FromSeconds(10)), Ct).AsTask();
		_clock.Advance(TimeSpan.FromSeconds(10));
		_ = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await pending.WaitAsync(_patience, Ct));
		return answer;
	}

	/// <summary>
	/// Verifies that a coordinator that is given no clock measures on the system clock: a request that waits a short time for a device that stays busy gives up by itself, with the wait named in the busy error, without anybody
	/// moving a clock, and the device is granted again once the first lease is released. A clock that nobody moves would keep the request waiting until the safety net of the test ends it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WithoutAClock_GivesUpWaitingOnTheSystemClock()
	{
		// Arrange
		using StoreBackedDeviceLeaseCoordinator coordinator = new(new SimpleLeaseStore());
		DeviceLease first = await coordinator.AcquireAsync(Request(), Ct);

		// Act
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(TimeSpan.FromMilliseconds(50)), Ct).AsTask().WaitAsync(_patience, Ct));
		await first.DisposeAsync();
		await using DeviceLease second = await coordinator.AcquireAsync(Request(), Ct);

		// Assert
		Assert.Contains(DEVICE, busy.Message, StringComparison.Ordinal);
		Assert.Contains("Gave up waiting", busy.Message, StringComparison.Ordinal);
		Assert.InRange(first.FenceToken, 1, long.MaxValue);
		Assert.True(second.FenceToken > first.FenceToken);
	}

	/// <summary>
	/// Verifies that a grant the coordinator cannot use (it holds no slot, more slots than were claimed, or no time-to-live) is a failure of the store, with the fixed text and the bounded reason in the log, and that the grant is released
	/// in the store at once instead of lapsing.
	/// </summary>
	/// <param name="slots">The slots the grant holds.</param>
	/// <param name="ttlSeconds">The time-to-live of the grant, in seconds.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(0, 30)]
	[InlineData(2, 30)]
	[InlineData(1, 0)]
	[InlineData(1, -1)]
	public async Task AcquireAsync_WhenTheGrantCannotBeUsed_IsAStoreFailure_AndReleasesTheGrant(int slots, int ttlSeconds)
	{
		// Arrange
		DeviceLeaseGrant unusable = (await TakeGrantDirectlyAsync()) with { Slots = slots, Ttl = TimeSpan.FromSeconds(ttlSeconds) };
		TaskCompletionSource<DeviceLeaseAcquisition> answer = new();
		answer.SetResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted, Grant = unusable });
		_store.AcquireHold = answer;

		// Act
		DeviceLeaseStoreException failure = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await _coordinator.AcquireAsync(Request(), Ct));

		// Assert
		Assert.Equal(STORE_UNAVAILABLE_TEXT, failure.Message);
		Assert.Equal(1, _store.ReleaseCalls);
		Assert.Contains("InvalidAnswer", Assert.Single(_logger.Entries).Message, StringComparison.Ordinal);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, (await _memory.TryAcquireAsync(Claim(), Ct)).Status);
	}

	/// <summary>
	/// Verifies that a coordinator that is disposed while the store is still answering a claim does not fail that claim, but hands out a lease whose heartbeat is stopped: it is not renewed and cannot be lost, and releasing it still
	/// releases the grant in the store.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheCoordinatorIsDisposedWhileTheStoreAnswers_GrantsALeaseThatIsNotRenewed()
	{
		// Arrange
		DeviceLeaseGrant grant = await TakeGrantDirectlyAsync();
		TaskCompletionSource<DeviceLeaseAcquisition> answer = new();
		_store.AcquireHold = answer;
		Task<DeviceLease> pending = _coordinator.AcquireAsync(Request(), Ct).AsTask();
		Assert.False(pending.IsCompleted);
		_coordinator.Dispose();

		// Act
		answer.SetResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted, Grant = grant });
		DeviceLease lease = await pending.WaitAsync(_patience, Ct);
		_clock.Advance(TimeSpan.FromMinutes(1));
		bool lostWhileHeld = lease.LostToken.IsCancellationRequested;
		int renewals = _store.RenewCalls;
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(grant.FenceToken, lease.FenceToken);
		Assert.Equal(0, renewals);
		Assert.False(lostWhileHeld);
		Assert.Equal(1, _store.ReleaseCalls);
	}

	/// <summary>
	/// Verifies that a request that waits without a limit keeps waiting without a limit for the local slots when the store fails under the policy that fails open: the second request is still waiting after hours, and gets its local lease, with the
	/// fencing token 0, when the first one is released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreFailsUnderFailOpenWithoutAWaitLimit_WaitsForTheLocalSlotWithoutALimit()
	{
		// Arrange
		_store.AcquireFailure = new IOException("db01 down");
		DeviceLeaseRequest request = Request(Timeout.InfiniteTimeSpan, DeviceLeaseFailurePolicy.FailOpen);
		DeviceLease first = await _coordinator.AcquireAsync(request, Ct);
		Task<DeviceLease> second = _coordinator.AcquireAsync(request, Ct).AsTask();

		// Act
		_clock.Advance(TimeSpan.FromHours(3));
		bool grantedBeforeTheRelease = second.IsCompleted;
		await first.DisposeAsync();
		await using DeviceLease lease = await second.WaitAsync(_patience, Ct);

		// Assert
		Assert.False(grantedBeforeTheRelease);
		Assert.Equal(StoreBackedDeviceLeaseCoordinator.LOCAL_FENCE_TOKEN, first.FenceToken);
		Assert.Equal(StoreBackedDeviceLeaseCoordinator.LOCAL_FENCE_TOKEN, lease.FenceToken);
		Assert.Equal(1, lease.Slots);
	}

	/// <summary>
	/// Verifies that a request whose wait limit has already passed when the store fails under the policy that fails open is granted a local lease if a local slot is free, without waiting and without an error about its negative
	/// remaining wait, and is refused as busy, at once, when the local slot is taken.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheWaitHasPassedWhenTheStoreFailsUnderFailOpen_UsesTheLocalLimitWithoutWaiting()
	{
		// Arrange
		TaskCompletionSource<DeviceLeaseAcquisition> answer = new();
		_store.AcquireHold = answer;
		Task<DeviceLease> pending = _coordinator.AcquireAsync(Request(TimeSpan.FromSeconds(1), DeviceLeaseFailurePolicy.FailOpen), Ct).AsTask();
		_clock.Advance(TimeSpan.FromSeconds(2));
		Assert.False(pending.IsCompleted);

		// Act
		answer.SetException(new IOException("db01 down"));
		await using DeviceLease lease = await pending.WaitAsync(_patience, Ct);
		_ = await Assert.ThrowsAsync<DeviceBusyException>(async () => await _coordinator.AcquireAsync(Request(policy: DeviceLeaseFailurePolicy.FailOpen), Ct));

		// Assert
		Assert.Equal(StoreBackedDeviceLeaseCoordinator.LOCAL_FENCE_TOKEN, lease.FenceToken);
	}

	/// <summary>
	/// Verifies that a request that waits without a limit, with a token that cannot be cancelled, asks the store with that token as it is (no timer and no linked token are made), and still finds the slot when another holder releases it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WithAnUnlimitedWaitAndATokenThatCannotBeCancelled_AsksTheStoreDirectly()
	{
		// Arrange
		DeviceLeaseRequest request = Request(Timeout.InfiniteTimeSpan);
		DeviceLease first = await _coordinator.AcquireAsync(request, CancellationToken.None);
		Task<DeviceLease> second = _coordinator.AcquireAsync(request, CancellationToken.None).AsTask();
		bool grantedBeforeTheRelease = second.IsCompleted;

		// Act
		await first.DisposeAsync();
		await using DeviceLease lease = await second.WaitAsync(_patience, Ct);

		// Assert
		Assert.False(grantedBeforeTheRelease);
		Assert.False(_store.LastAcquireToken.CanBeCanceled);
		Assert.True(lease.FenceToken > first.FenceToken);
	}

	/// <summary>
	/// Verifies that the answer of the store to a claim that was abandoned is of no consequence when it carries no grant, whether the store says busy or answers nothing: nothing is released and nothing more is logged.
	/// </summary>
	/// <param name="busy"><see langword="true"/> when the late answer is busy; <see langword="false"/> when it is <see langword="null"/>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AcquireAsync_WhenAnAbandonedClaimIsAnsweredWithoutAGrantLater_ReleasesNothing(bool busy)
	{
		// Arrange
		TaskCompletionSource<DeviceLeaseAcquisition> answer = await AbandonAClaimAsync();
		int entriesBefore = _logger.Entries.Count;

		// Act
		answer.SetResult(busy ? new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Busy } : null!);

		// Assert
		Assert.Equal(0, _store.ReleaseCalls);
		Assert.Equal(entriesBefore, _logger.Entries.Count);
	}

	/// <summary>
	/// Verifies that a store whose abandoned claim fails later does not disturb the coordinator: the failure is read and dropped, so the runtime never reports it as an unobserved task exception, nothing is released, nothing of the
	/// failure is logged, and the next request is granted. The test does not read the task of the claim itself, since reading it would hide a missing observer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenAnAbandonedClaimFailsLater_ItsFailureIsReadAndDropped()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(LATE_CLAIM_FAULT);

		// Act
		await AbandonAClaimThatFailsLaterAsync();
		await UnobservedFaultWatch.SettleAsync(Ct);
		await using DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);

		// Assert
		Assert.Equal(0, watch.Count);
		Assert.Equal(0, _store.ReleaseCalls);
		Assert.DoesNotContain(LATE_CLAIM_FAULT, _logger.AllText, StringComparison.Ordinal);
		_ = Assert.Single(_logger.Entries);
		Assert.True(lease.FenceToken >= 1);
	}

	/// <summary>
	/// Verifies that an answer of the store to the release of a lease that comes after the release ran out of time changes nothing, whether the store lets the release go or fails it: the one line that was logged when the limit passed
	/// stays the only one, and the store is not asked to release a second time.
	/// </summary>
	/// <param name="fails"><see langword="true"/> when the late answer is a failure; <see langword="false"/> when the release goes through.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Release_WhenTheAbandonedReleaseEndsLater_AddsNoLineAndNoSecondRelease(bool fails)
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		TaskCompletionSource release = new();
		_store.ReleaseHold = release;
		Task disposal = lease.DisposeAsync().AsTask();
		_clock.Advance(TimeSpan.FromSeconds(5));
		await disposal.WaitAsync(_patience, Ct);
		int entriesAtTheLimit = _logger.Entries.Count;
		int releasesAtTheLimit = _store.ReleaseCalls;

		// Act
		if (fails)
		{
			release.SetException(new IOException("db01 down"));
		}
		else
		{
			release.SetResult();
		}

		// Assert
		Assert.Equal(1, entriesAtTheLimit);
		Assert.Equal(1, releasesAtTheLimit);
		Assert.Equal(entriesAtTheLimit, _logger.Entries.Count);
		Assert.Equal(releasesAtTheLimit, _store.ReleaseCalls);
		Assert.DoesNotContain("db01", _logger.AllText, StringComparison.Ordinal);
	}

	// The claim is given up on at its limit, and then the store fails it. Nothing here may keep the task of the claim alive afterwards, so that the runtime can finalize it if nobody read its failure: the hold of the store is cleared too.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task AbandonAClaimThatFailsLaterAsync()
	{
		TaskCompletionSource<DeviceLeaseAcquisition> answer = await AbandonAClaimAsync();
		answer.SetException(new IOException(LATE_CLAIM_FAULT));
		_store.AcquireHold = null;
	}
}
