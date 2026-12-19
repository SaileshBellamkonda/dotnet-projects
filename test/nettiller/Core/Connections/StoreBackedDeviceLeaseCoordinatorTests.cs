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
public sealed partial class StoreBackedDeviceLeaseCoordinatorTests : IDisposable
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
	/// Verifies that the disposal stops every heartbeat, tells every holder that its lease is lost, releases nothing on its behalf, since it may still be connected, and refuses new requests.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Dispose_CancelsTheLostTokenOfEveryHeldLease_StopsTheHeartbeats_AndRefusesNewRequests()
	{
		// Arrange
		DeviceLease released = await _coordinator.AcquireAsync(Request("released:22"), Ct);
		await released.DisposeAsync();
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		DeviceLease other = await _coordinator.AcquireAsync(Request("other:22", policy: DeviceLeaseFailurePolicy.FailOpen), Ct);
		int told = 0;
		_ = lease.LostToken.Register(() => told++);

		// Act
		_coordinator.Dispose();
		_coordinator.Dispose();
		_clock.Advance(TimeSpan.FromHours(1));

		// Assert
		Assert.True(lease.LostToken.IsCancellationRequested);
		Assert.True(other.LostToken.IsCancellationRequested);
		Assert.False(released.LostToken.IsCancellationRequested);
		Assert.Equal(1, told);
		Assert.Equal(1, _store.ReleaseCalls);
		Assert.Equal(0, _store.RenewCalls);
		Assert.Equal(0, _clock.LiveTimerCount);
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await _coordinator.AcquireAsync(Request(), Ct));
		await lease.DisposeAsync();
		await other.DisposeAsync();
		Assert.Equal(3, _store.ReleaseCalls);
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
