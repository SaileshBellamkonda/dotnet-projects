// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of what is particular to <see cref="StoreBackedDeviceLeaseCoordinator"/>, beyond the lease coordinator contract: the claim it builds, the heartbeat that renews a lease at a third of its time-to-live, the lost token, the failure
/// policy when the store fails, the poll of a wait, and the release. Everything runs on a fake clock, and the renewals run inline on the clock that advances them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StoreBackedDeviceLeaseCoordinatorTests : IDisposable
{
	private const string DEVICE = "Sw01.Example:22";

	private const string CANONICAL = "SW01.EXAMPLE:22";

	private const string STORE_UNAVAILABLE_TEXT = "The lease store could not be reached, so no lease was granted.";

	private static readonly TimeSpan _ttl = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _beat = TimeSpan.FromSeconds(10);

	// The safety net of a wait for something that another thread does: it only keeps a broken test from hanging, it is never the thing a test waits on.
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _clock = new();

	private readonly SimpleLeaseStore _memory;

	private readonly FaultableLeaseStore _store;

	private readonly CapturingLogger _logger = new();

	private readonly StoreBackedDeviceLeaseCoordinator _coordinator;

	/// <summary>Initializes a new instance of the <see cref="StoreBackedDeviceLeaseCoordinatorTests"/> class.</summary>
	public StoreBackedDeviceLeaseCoordinatorTests()
	{
		_memory = new SimpleLeaseStore(_clock);
		_store = new FaultableLeaseStore(_memory);
		_coordinator = new StoreBackedDeviceLeaseCoordinator(_store, _clock, _logger);
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _coordinator.Dispose();

	private static DeviceLeaseRequest Request(string key = DEVICE, int capacity = 1, int slots = 1, TimeSpan? wait = null, DeviceLeaseFailurePolicy policy = DeviceLeaseFailurePolicy.FailClosed, TimeSpan? ttl = null) => new()
	{
		Key = key,
		Capacity = capacity,
		Slots = slots,
		WaitTimeout = wait ?? TimeSpan.Zero,
		Ttl = ttl ?? _ttl,
		FailurePolicy = policy,
	};

	private static DeviceLeaseClaim Claim(int capacity = 1) => new() { Key = CANONICAL, Capacity = capacity, Ttl = _ttl };

	private async Task<DeviceLeaseAcquisition> AskStoreDirectlyAsync() => await _memory.TryAcquireAsync(Claim(), Ct);

	#region The claim

	/// <summary>
	/// Verifies that the claim the coordinator makes carries the trimmed key folded to upper case, the slots, the capacity and the time-to-live of the request, and that the lease keeps the trimmed key as the caller wrote it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_BuildsTheClaimFromTheRequest_AndTheLeaseKeepsTheTrimmedKey()
	{
		// Arrange
		DeviceLeaseRequest request = Request("  " + DEVICE + " ", capacity: 3, slots: 2, ttl: TimeSpan.FromSeconds(20));

		// Act
		await using DeviceLease lease = await _coordinator.AcquireAsync(request, Ct);

		// Assert
		DeviceLeaseClaim claim = Assert.Single(_store.Claims);
		Assert.Equal(new DeviceLeaseClaim { Key = CANONICAL, Slots = 2, Capacity = 3, Ttl = TimeSpan.FromSeconds(20) }, claim);
		Assert.Equal(DEVICE, lease.Key);
		Assert.Equal(2, lease.Slots);
	}

	/// <summary>
	/// Verifies that the fencing token of a lease is the one the store granted, and that it grows with every grant.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_GivesTheLeaseTheFenceTokenOfTheStore()
	{
		// Act
		DeviceLease first = await _coordinator.AcquireAsync(Request(), Ct);
		await first.DisposeAsync();
		await using DeviceLease second = await _coordinator.AcquireAsync(Request(), Ct);

		// Assert
		Assert.True(first.FenceToken > 0);
		Assert.True(second.FenceToken > first.FenceToken);
	}

	#endregion

	#region The heartbeat

	/// <summary>
	/// Verifies that a lease is renewed at a third of its time-to-live: not a tick before, once at the third, and again at each further third.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_RenewsAtAThirdOfTheTtl_NotBefore()
	{
		// Arrange
		await using DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);

		// Act and Assert
		_clock.Advance(_beat - TimeSpan.FromTicks(1));
		Assert.Equal(0, _store.RenewCalls);

		_clock.Advance(TimeSpan.FromTicks(1));
		Assert.Equal(1, _store.RenewCalls);

		_clock.Advance(_beat);
		Assert.Equal(2, _store.RenewCalls);
		Assert.False(lease.LostToken.IsCancellationRequested);
	}

	/// <summary>
	/// Verifies that a lease that is renewed stays alive for far longer than its time-to-live: after ten minutes of a thirty-second time-to-live it is still held, so no other claim fits, and releasing it frees the slot.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_KeepsTheLeaseAliveForManyTtls_UntilItIsReleased()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);

		// Act
		_clock.Advance(TimeSpan.FromMinutes(10));

		// Assert
		Assert.Equal(60, _store.RenewCalls);
		Assert.False(lease.LostToken.IsCancellationRequested);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, (await AskStoreDirectlyAsync()).Status);

		await lease.DisposeAsync();
		DeviceLeaseAcquisition after = await AskStoreDirectlyAsync();
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, after.Status);
	}

	/// <summary>
	/// Verifies that a renewal the store answers with false loses the lease under either policy: the lost token fires, the heartbeat stops, and disposing the lease still works.
	/// </summary>
	/// <param name="policy">The failure policy of the request.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceLeaseFailurePolicy.FailClosed)]
	[InlineData(DeviceLeaseFailurePolicy.FailOpen)]
	public async Task Heartbeat_WhenTheStoreAnswersFalse_LosesTheLease_UnderBothPolicies(DeviceLeaseFailurePolicy policy)
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(policy: policy), Ct);
		_store.RenewAnswer = false;

		// Act
		_clock.Advance(_beat);
		_clock.Advance(TimeSpan.FromMinutes(1));

		// Assert
		Assert.True(lease.LostToken.IsCancellationRequested);
		Assert.Equal(1, _store.RenewCalls);
		await lease.DisposeAsync();
	}

	/// <summary>
	/// Verifies that a heartbeat that did not run in time loses the lease: the store lapsed the grant on its own clock and another worker took the slot, and the first renewal that follows is answered with false, which fires
	/// the lost token and leaves the new holder alone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_AfterAMissedBeat_LosesTheLease_AndLeavesTheNewHolderAlone()
	{
		// Arrange
		ManualTimeProvider storeClock = new();
		ManualTimeProvider workerClock = new();
		SimpleLeaseStore store = new(storeClock);
		using StoreBackedDeviceLeaseCoordinator worker = new(store, workerClock);
		DeviceLease lease = await worker.AcquireAsync(Request(), Ct);

		// The worker stood still (its clock did not move, so no beat ran) while the store went on and lapsed the grant; another worker took the slot.
		storeClock.Advance(_ttl + TimeSpan.FromSeconds(1));
		DeviceLeaseAcquisition other = await store.TryAcquireAsync(Claim(), Ct);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, other.Status);
		Assert.False(lease.LostToken.IsCancellationRequested);

		// Act
		workerClock.Advance(_beat);

		// Assert
		Assert.True(lease.LostToken.IsCancellationRequested);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, (await store.TryAcquireAsync(Claim(), Ct)).Status);
		await lease.DisposeAsync();
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, (await store.TryAcquireAsync(Claim(), Ct)).Status);
	}

	/// <summary>
	/// Verifies that renewals that throw lose the lease under the policy that fails closed once the time-to-live has run out since the last renewal that worked: the first two beats are retried, and the third finds the
	/// time-to-live spent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenRenewalsThrowPastTheTtl_LosesTheLease_UnderFailClosed()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(policy: DeviceLeaseFailurePolicy.FailClosed), Ct);
		_store.RenewFailure = new InvalidOperationException("the store is down");

		// Act and Assert
		_clock.Advance(_beat);
		Assert.False(lease.LostToken.IsCancellationRequested);
		_clock.Advance(_beat);
		Assert.False(lease.LostToken.IsCancellationRequested);
		_clock.Advance(_beat);
		Assert.True(lease.LostToken.IsCancellationRequested);
		Assert.Equal(2, _store.RenewCalls);
		await lease.DisposeAsync();
	}

	/// <summary>
	/// Verifies that renewals that throw never lose a lease under the policy that fails open: the read goes on under the limit of the process, however long the store stays down.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenRenewalsThrowPastTheTtl_KeepsTheLease_UnderFailOpen()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(policy: DeviceLeaseFailurePolicy.FailOpen), Ct);
		_store.RenewFailure = new InvalidOperationException("the store is down");

		// Act
		_clock.Advance(TimeSpan.FromMinutes(5));

		// Assert
		Assert.False(lease.LostToken.IsCancellationRequested);
		Assert.Equal(30, _store.RenewCalls);
		await lease.DisposeAsync();
	}

	/// <summary>
	/// Verifies that a renewal that throws and is followed by one that works does not lose the lease: the failure is retried at the next beat, and the time-to-live counts from the renewal that worked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenOneRenewalThrowsAndTheNextWorks_KeepsTheLease()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(policy: DeviceLeaseFailurePolicy.FailClosed), Ct);
		_store.RenewFailure = new InvalidOperationException("the store blinked");
		_clock.Advance(_beat);
		_store.RenewFailure = null;

		// Act
		_clock.Advance(TimeSpan.FromMinutes(5));

		// Assert
		Assert.False(lease.LostToken.IsCancellationRequested);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, (await AskStoreDirectlyAsync()).Status);
		await lease.DisposeAsync();
	}

	/// <summary>
	/// Verifies that a lost callback that throws does not escape the heartbeat: the clock that fires the timer sees no exception, and the token is cancelled.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenALostCallbackThrows_DoesNotThrowFromTheClock()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		using CancellationTokenRegistration registration = lease.LostToken.Register(static () => throw new InvalidOperationException("a callback of the host"));
		_store.RenewAnswer = false;

		// Act
		Exception? thrown = Record.Exception(() => _clock.Advance(_beat));

		// Assert
		Assert.Null(thrown);
		Assert.True(lease.LostToken.IsCancellationRequested);
		await lease.DisposeAsync();
	}

	/// <summary>
	/// Verifies that a lease that is being released never fires its lost token because of a renewal that was in flight: the store handled the release first and answers the renewal false, which is the normal end of a
	/// lease and not the loss of one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenTheLeaseIsBeingReleased_AndTheRenewalInFlightIsAnsweredFalse_DoesNotFireTheLostToken()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		TaskCompletionSource<bool> renewal = new();
		TaskCompletionSource release = new();
		_store.RenewHold = renewal;
		_store.ReleaseHold = release;
		_clock.Advance(_beat);
		Assert.Equal(1, _store.RenewCalls);

		// Act
		ValueTask disposal = lease.DisposeAsync();
		renewal.SetResult(false);
		release.SetResult();
		await disposal;

		// Assert
		Assert.False(lease.LostToken.IsCancellationRequested);
		Assert.Empty(_logger.Entries);
	}

	/// <summary>
	/// Verifies that a renewal that fails while the lease is being released is no failure of the heartbeat: nothing is logged, and a lease that fails closed is not lost although its time-to-live has passed since the last
	/// renewal that worked, because the caller has let it go.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenTheLeaseIsBeingReleased_AndTheRenewalInFlightFails_LogsNothing_AndDoesNotLoseTheLease()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(policy: DeviceLeaseFailurePolicy.FailClosed, ttl: TimeSpan.FromSeconds(6)), Ct);
		TaskCompletionSource<bool> renewal = new();
		TaskCompletionSource release = new();
		_store.RenewHold = renewal;
		_store.ReleaseHold = release;
		_clock.Advance(TimeSpan.FromSeconds(2));

		// Act
		ValueTask disposal = lease.DisposeAsync();
		_clock.Advance(TimeSpan.FromSeconds(4));
		renewal.SetException(new InvalidOperationException("the store went away"));
		release.SetResult();
		await disposal;

		// Assert
		Assert.False(lease.LostToken.IsCancellationRequested);
		Assert.Empty(_logger.Entries);
	}

	#endregion

	#region Release and dispose

	/// <summary>
	/// Verifies that releasing a lease stops its heartbeat and releases the grant in the store once, and that a lease that is released normally never fires its lost token.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Release_StopsTheHeartbeat_ReleasesTheGrantOnce_AndNeverFiresTheLostToken()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);

		// Act
		await lease.DisposeAsync();
		await lease.DisposeAsync();
		_clock.Advance(TimeSpan.FromHours(1));

		// Assert
		Assert.Equal(0, _store.RenewCalls);
		Assert.Equal(1, _store.ReleaseCalls);
		Assert.Equal(0, _clock.LiveTimerCount);
		Assert.False(lease.LostToken.IsCancellationRequested);
	}

	/// <summary>
	/// Verifies that a store that fails a release does not make the release of the lease throw, that the failure is logged by its bounded type name only, and that the slot lapses by its time-to-live for the next waiter.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Release_WhenTheStoreFails_DoesNotThrow_LogsTheTypeOnly_AndTheSlotLapses()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		Task<DeviceLease> waiter = _coordinator.AcquireAsync(Request(wait: TimeSpan.FromMinutes(5)), Ct).AsTask();
		_store.ReleaseFailure = new InvalidOperationException("db01.corp.example refused password=hunter2");

		// Act
		await lease.DisposeAsync();
		_clock.Advance(_ttl + TimeSpan.FromSeconds(1));
		await using DeviceLease next = await waiter.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		CapturedLog entry = Assert.Single(_logger.Entries, static log => log.Level == LogLevel.Warning);
		Assert.Contains("InvalidOperationException", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("db01", _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", _logger.AllText, StringComparison.Ordinal);
		Assert.Null(entry.Exception);
	}

	/// <summary>
	/// Verifies that a store whose release never returns cannot hang the disposal of a lease: the release is given the shorter of the time-to-live of the grant and five seconds on the clock of the coordinator, and a release that
	/// runs out of time is a failed release, logged by the bounded type name, as any release that fails is.
	/// </summary>
	/// <param name="ttlSeconds">The time-to-live of the lease, in seconds.</param>
	/// <param name="limitSeconds">The time the release is given, in seconds.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(30, 5)]
	[InlineData(2, 2)]
	public async Task Release_WhenTheStoreNeverReturns_EndsAtTheLimit_AndLogsTheFailure(int ttlSeconds, int limitSeconds)
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(ttl: TimeSpan.FromSeconds(ttlSeconds)), Ct);
		_store.ReleaseHold = new TaskCompletionSource();
		Task disposal = lease.DisposeAsync().AsTask();
		Assert.False(disposal.IsCompleted);

		// Act
		_clock.Advance(TimeSpan.FromSeconds(limitSeconds) - TimeSpan.FromTicks(1));
		Assert.False(disposal.IsCompleted);
		_clock.Advance(TimeSpan.FromTicks(1));
		await disposal.WaitAsync(_patience, Ct);

		// Assert
		CapturedLog entry = Assert.Single(_logger.Entries, static log => log.Level == LogLevel.Warning);
		Assert.Contains("TimeoutException", entry.Message, StringComparison.Ordinal);
		Assert.False(lease.LostToken.IsCancellationRequested);
	}

	/// <summary>
	/// Verifies that disposing the coordinator stops the heartbeat of every lease that is still held, and that the coordinator then refuses new requests.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Dispose_StopsEveryHeartbeat_AndRefusesNewRequests()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		DeviceLease other = await _coordinator.AcquireAsync(Request("other:22"), Ct);

		// Act
		_coordinator.Dispose();
		_clock.Advance(TimeSpan.FromHours(1));

		// Assert
		Assert.Equal(0, _store.RenewCalls);
		Assert.Equal(0, _clock.LiveTimerCount);
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await _coordinator.AcquireAsync(Request(), Ct));
		await lease.DisposeAsync();
		await other.DisposeAsync();
	}

	#endregion

	#region A store that fails

	/// <summary>
	/// Verifies that a store failure under the policy that fails closed ends the request with a <see cref="DeviceLeaseStoreException"/> whose message is fixed and which has no inner exception and no text of the store, that the
	/// request holds nothing, and that the failure is logged once, by the bounded type name of the cause.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreFails_UnderFailClosed_ThrowsDeviceLeaseStoreException_WithFixedText()
	{
		// Arrange
		_store.AcquireFailure = new InvalidOperationException("db01.corp.example refused password=hunter2");

		// Act
		DeviceLeaseStoreException failure = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await _coordinator.AcquireAsync(Request(policy: DeviceLeaseFailurePolicy.FailClosed), Ct));

		// Assert
		Assert.Equal(STORE_UNAVAILABLE_TEXT, failure.Message);
		Assert.Null(failure.InnerException);
		CapturedLog entry = Assert.Single(_logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Contains("InvalidOperationException", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("db01", _logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", _logger.AllText, StringComparison.Ordinal);

		_store.AcquireFailure = null;
		await using DeviceLease again = await _coordinator.AcquireAsync(Request(), Ct);
	}

	/// <summary>
	/// Verifies that a store failure under the policy that fails open grants a lease under the limit of the local process, with the fencing token 0 (the store gave none), no timer and no lost token that can fire; a second
	/// request for the same device is refused as busy by the local limit, and the lease frees the slot when it is released, without a call to the store.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreFails_UnderFailOpen_GrantsALocalLeaseWithFenceZero()
	{
		// Arrange
		_store.AcquireFailure = new InvalidOperationException("the store is down");

		// Act
		DeviceLease lease = await _coordinator.AcquireAsync(Request(policy: DeviceLeaseFailurePolicy.FailOpen), Ct);
		_ = await Assert.ThrowsAsync<DeviceBusyException>(async () => await _coordinator.AcquireAsync(Request(policy: DeviceLeaseFailurePolicy.FailOpen), Ct));
		_clock.Advance(TimeSpan.FromHours(1));

		// Assert
		Assert.Equal(0, lease.FenceToken);
		Assert.Equal(1, lease.Slots);
		Assert.Equal(DEVICE, lease.Key);
		Assert.False(lease.LostToken.CanBeCanceled);
		Assert.Equal(0, _clock.LiveTimerCount);
		await lease.DisposeAsync();
		await using DeviceLease again = await _coordinator.AcquireAsync(Request(policy: DeviceLeaseFailurePolicy.FailOpen), Ct);
		Assert.Equal(0, _store.ReleaseCalls);
	}

	/// <summary>
	/// Verifies that a store that fails while a request waits ends the wait at once with the answer of the policy, not after the wait limit: the request gets the exception under the policy that fails closed, and a local lease
	/// under the policy that fails open.
	/// </summary>
	/// <param name="policy">The failure policy of the waiting request.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceLeaseFailurePolicy.FailClosed)]
	[InlineData(DeviceLeaseFailurePolicy.FailOpen)]
	public async Task AcquireAsync_WhenTheStoreFailsWhileWaiting_AppliesThePolicyAtOnce(DeviceLeaseFailurePolicy policy)
	{
		// Arrange
		await using DeviceLease holder = await _coordinator.AcquireAsync(Request(policy: policy), Ct);
		Task<DeviceLease> waiter = _coordinator.AcquireAsync(Request(wait: TimeSpan.FromHours(1), policy: policy), Ct).AsTask();
		Assert.False(waiter.IsCompleted);
		_store.AcquireFailure = new InvalidOperationException("the store went down");

		// Act
		_clock.Advance(TimeSpan.FromMilliseconds(250));

		// Assert
		if (policy == DeviceLeaseFailurePolicy.FailClosed)
		{
			_ = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await waiter.WaitAsync(TimeSpan.FromSeconds(10), Ct));
		}
		else
		{
			await using DeviceLease local = await waiter.WaitAsync(TimeSpan.FromSeconds(10), Ct);
			Assert.Equal(0, local.FenceToken);
		}
	}

	/// <summary>
	/// Verifies that a cancellation of the caller that the store reports is a cancellation and not a store failure: no exception of the store is made of it and nothing is logged.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheCallerCancelsDuringTheStoreCall_ThrowsOperationCanceled_AndLogsNothing()
	{
		// Arrange
		using CancellationTokenSource cancellation = new();
		_store.OnAcquire = () =>
		{
			cancellation.Cancel();
			throw new OperationCanceledException(cancellation.Token);
		};

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await _coordinator.AcquireAsync(Request(), cancellation.Token));

		// Assert
		Assert.Empty(_logger.Entries);
	}

	/// <summary>
	/// Verifies that a cancellation the store raises on its own, not on the token of the caller, is a store failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreCancelsOnItsOwn_IsAStoreFailure()
	{
		// Arrange
		_store.AcquireFailure = new OperationCanceledException("the store gave up");

		// Act and Assert
		_ = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await _coordinator.AcquireAsync(Request(), Ct));
	}

	/// <summary>
	/// Verifies that an answer that contradicts its status (granted, and no grant) is treated as an unavailable store.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreAnswersGrantedWithoutAGrant_IsAStoreFailure()
	{
		// Arrange
		_store.GrantedWithoutAGrant = true;

		// Act and Assert
		_ = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await _coordinator.AcquireAsync(Request(), Ct));
	}

	/// <summary>
	/// Verifies that a store that answers a claim with nothing at all is an unavailable store, as an answer that contradicts its status is: the policy of the request applies, and the caller never sees a
	/// <see cref="NullReferenceException"/>.
	/// </summary>
	/// <param name="policy">The failure policy of the request.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceLeaseFailurePolicy.FailClosed)]
	[InlineData(DeviceLeaseFailurePolicy.FailOpen)]
	public async Task AcquireAsync_WhenTheStoreAnswersNull_IsAStoreFailure_UnderBothPolicies(DeviceLeaseFailurePolicy policy)
	{
		// Arrange
		_store.NullAnswer = true;

		// Act
		if (policy == DeviceLeaseFailurePolicy.FailClosed)
		{
			_ = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await _coordinator.AcquireAsync(Request(policy: policy), Ct));
		}
		else
		{
			await using DeviceLease local = await _coordinator.AcquireAsync(Request(policy: policy), Ct);
			Assert.Equal(0, local.FenceToken);
		}

		// Assert
		CapturedLog entry = Assert.Single(_logger.Entries);
		Assert.Contains("InvalidAnswer", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a grant with the fencing token 0 is not usable: 0 is the token of a lease that no store gave (a lease under the local limit), so a store that hands it out would make a real grant look local to a
	/// downstream that fences. The answer is an unavailable store, and the grant is given back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreGrantsTheFenceZero_IsAStoreFailure_AndReleasesTheGrant()
	{
		// Arrange
		_store.ZeroFence = true;

		// Act
		_ = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await _coordinator.AcquireAsync(Request(), Ct));

		// Assert
		Assert.Equal(1, _store.ReleaseCalls);
		Assert.Equal(0, _clock.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a store whose call never returns is bounded by the wait limit of the request, and that the expiry is a store failure: under the policy that fails closed the request fails with a
	/// <see cref="DeviceLeaseStoreException"/> exactly when the limit has passed on the clock of the coordinator, the token the store was given is cancelled, and the failure is logged by the bounded type name.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreNeverAnswers_UnderFailClosed_FailsWhenTheWaitLimitHasPassed()
	{
		// Arrange
		_store.AcquireHold = new TaskCompletionSource<DeviceLeaseAcquisition>();
		Task<DeviceLease> pending = _coordinator.AcquireAsync(Request(wait: TimeSpan.FromSeconds(10), policy: DeviceLeaseFailurePolicy.FailClosed), Ct).AsTask();

		// Act
		_clock.Advance(TimeSpan.FromSeconds(10) - TimeSpan.FromTicks(1));
		Assert.False(pending.IsCompleted);
		_clock.Advance(TimeSpan.FromTicks(1));

		// Assert
		DeviceLeaseStoreException failure = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await pending.WaitAsync(_patience, Ct));
		Assert.Equal(STORE_UNAVAILABLE_TEXT, failure.Message);
		Assert.True(_store.LastAcquireToken.IsCancellationRequested);
		CapturedLog entry = Assert.Single(_logger.Entries);
		Assert.Contains("TimeoutException", entry.Message, StringComparison.Ordinal);
		Assert.Equal(0, _clock.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the expiry of a call that never returns is handled by the policy that fails open as any store failure is: the request gets a lease under the local limit with the fencing token 0.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreNeverAnswers_UnderFailOpen_GrantsALocalLeaseWhenTheWaitLimitHasPassed()
	{
		// Arrange
		_store.AcquireHold = new TaskCompletionSource<DeviceLeaseAcquisition>();
		Task<DeviceLease> pending = _coordinator.AcquireAsync(Request(wait: TimeSpan.FromSeconds(10), policy: DeviceLeaseFailurePolicy.FailOpen), Ct).AsTask();

		// Act
		_clock.Advance(TimeSpan.FromSeconds(10));

		// Assert
		await using DeviceLease local = await pending.WaitAsync(_patience, Ct);
		Assert.Equal(0, local.FenceToken);
		Assert.Equal(DEVICE, local.Key);
	}

	/// <summary>
	/// Verifies that a request that does not wait (a probe) still gives the store a short time to answer: the wait limit of zero is not the limit of a call, so the call is bounded by a floor of five seconds.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheRequestDoesNotWait_BoundsTheStoreCallByAFloorOfFiveSeconds()
	{
		// Arrange
		_store.AcquireHold = new TaskCompletionSource<DeviceLeaseAcquisition>();
		Task<DeviceLease> pending = _coordinator.AcquireAsync(Request(wait: TimeSpan.Zero), Ct).AsTask();

		// Act
		_clock.Advance(TimeSpan.FromSeconds(5) - TimeSpan.FromTicks(1));
		Assert.False(pending.IsCompleted);
		_clock.Advance(TimeSpan.FromTicks(1));

		// Assert
		_ = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await pending.WaitAsync(_patience, Ct));
	}

	/// <summary>
	/// Verifies that a request that waits without limit does not bound the store call, however long it takes, and that the caller can still cancel it although the store ignores its token.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheRequestWaitsWithoutLimit_DoesNotBoundTheStoreCall_ButTheCallerCanCancel()
	{
		// Arrange
		_store.AcquireHold = new TaskCompletionSource<DeviceLeaseAcquisition>();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<DeviceLease> pending = _coordinator.AcquireAsync(Request(wait: Timeout.InfiniteTimeSpan), cancellation.Token).AsTask();

		// Act
		_clock.Advance(TimeSpan.FromHours(1));
		Assert.False(pending.IsCompleted);
		await cancellation.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending.WaitAsync(_patience, Ct));
		Assert.Empty(_logger.Entries);
	}

	/// <summary>
	/// Verifies that a store that ignores its token and answers an abandoned claim with a grant after all does not leave the slots taken: nobody holds that grant, so the coordinator releases it when it arrives, and the
	/// slots are free at once and not after the time-to-live.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreAnswersAfterTheClaimWasAbandoned_ReleasesTheGrantItCarries()
	{
		// Arrange
		DeviceLeaseGrant late = (await AskStoreDirectlyAsync()).Grant!;
		TaskCompletionSource<DeviceLeaseAcquisition> answer = new();
		_store.AcquireHold = answer;
		Task<DeviceLease> pending = _coordinator.AcquireAsync(Request(wait: TimeSpan.FromSeconds(10)), Ct).AsTask();
		_clock.Advance(TimeSpan.FromSeconds(10));
		_ = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await pending.WaitAsync(_patience, Ct));
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, (await AskStoreDirectlyAsync()).Status);

		// Act
		answer.SetResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted, Grant = late });

		// Assert
		Assert.Equal(1, _store.ReleaseCalls);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, (await AskStoreDirectlyAsync()).Status);
	}

	#endregion

	#region Waiting

	/// <summary>
	/// Verifies that a waiter finds a slot that another process released, which the coordinator cannot see happen, at the next poll of the store.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenAnotherProcessReleases_TheWaiterFindsTheSlotAtTheNextPoll()
	{
		// Arrange
		DeviceLeaseGrant remote = (await AskStoreDirectlyAsync()).Grant!;
		Task<DeviceLease> waiter = _coordinator.AcquireAsync(Request(wait: TimeSpan.FromMinutes(1)), Ct).AsTask();
		Assert.False(waiter.IsCompleted);

		// Act
		await _memory.ReleaseAsync(remote, Ct);
		_clock.Advance(TimeSpan.FromMilliseconds(250));

		// Assert
		await using DeviceLease granted = await waiter.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		Assert.Equal(DEVICE, granted.Key);
	}

	/// <summary>
	/// Verifies that a store that says when to ask again is asked again then, which is sooner than the poll interval of the coordinator, and not before.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreSaysWhenToAskAgain_AsksAgainThen()
	{
		// Arrange
		_store.BusyHint = TimeSpan.FromMilliseconds(40);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<DeviceLease> waiter = _coordinator.AcquireAsync(Request(wait: TimeSpan.FromHours(1)), cancellation.Token).AsTask();
		Assert.Equal(1, _store.AcquireCalls);

		// Act and Assert
		_clock.Advance(TimeSpan.FromMilliseconds(39));
		Assert.Equal(1, _store.AcquireCalls);
		_clock.Advance(TimeSpan.FromMilliseconds(1));
		await _store.AcquireCallReached(2).WaitAsync(_patience, Ct);

		await cancellation.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waiter);
	}

	/// <summary>
	/// Verifies that a hint that is longer than the poll interval does not make the coordinator wait longer than the poll interval, because a holder in another process can release at any time.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheHintIsLongerThanThePollInterval_PollsAtTheInterval()
	{
		// Arrange
		_store.BusyHint = TimeSpan.FromHours(1);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<DeviceLease> waiter = _coordinator.AcquireAsync(Request(wait: TimeSpan.FromHours(2)), cancellation.Token).AsTask();

		// Act
		_clock.Advance(TimeSpan.FromMilliseconds(250));

		// Assert
		await _store.AcquireCallReached(2).WaitAsync(_patience, Ct);
		await cancellation.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waiter);
	}

	/// <summary>
	/// Verifies that a wait that the store keeps answering busy ends with a <see cref="DeviceBusyException"/> when its limit runs out, which is not a store failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenTheStoreKeepsAnsweringBusy_EndsWithDeviceBusyAtTheLimit()
	{
		// Arrange
		await using DeviceLease holder = await _coordinator.AcquireAsync(Request(), Ct);
		Task<DeviceLease> waiter = _coordinator.AcquireAsync(Request(wait: TimeSpan.FromSeconds(5)), Ct).AsTask();

		// Act
		await _clock.AdvanceUntilCompletedAsync(waiter, TimeSpan.FromSeconds(5), 100);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceBusyException>(async () => await waiter);
		Assert.Empty(_logger.Entries);
	}

	#endregion
}
