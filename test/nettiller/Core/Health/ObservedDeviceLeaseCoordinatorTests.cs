// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Tests of <see cref="ObservedDeviceLeaseCoordinator"/>: that it changes nothing a caller can see, and that it counts the held slots, the waiters, the busy rejections and the lost leases of any coordinator.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ObservedDeviceLeaseCoordinatorTests
{
	private static readonly TimeSpan _window = TimeSpan.FromMinutes(5);

	private readonly ManualTimeProvider _time = new();

	private readonly NetTillerLeaseCounters _counters;

	private readonly FakeCoordinator _inner = new();

	private readonly ObservedDeviceLeaseCoordinator _observed;

	public ObservedDeviceLeaseCoordinatorTests()
	{
		_counters = new NetTillerLeaseCounters(_time);
		_observed = new ObservedDeviceLeaseCoordinator(_inner, _counters);
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceLeaseRequest Request(string key = "device-a:22", int capacity = 2, int slots = 1) => new() { Key = key, Capacity = capacity, Slots = slots };

	private NetTillerLeaseCounts Counts() => _counters.Read(_window);

	/// <summary>
	/// Verifies that the request reaches the coordinator as it is and that the lease a caller gets has the key, the slots, the fencing token and the lost token of the lease that was granted.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_ForwardsTheRequest_AndKeepsTheIdentityOfTheLease()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		_inner.Grant = request => new DeviceLease(request.Key, 1, 42, () => ValueTask.CompletedTask, lost.Token);
		DeviceLeaseRequest request = Request();

		// Act
		await using DeviceLease lease = await _observed.AcquireAsync(request, Ct);

		// Assert
		Assert.Same(request, Assert.Single(_inner.Requests));
		Assert.Equal("device-a:22", lease.Key);
		Assert.Equal(1, lease.Slots);
		Assert.Equal(42, lease.FenceToken);
		Assert.Equal(lost.Token, lease.LostToken);
	}

	/// <summary>
	/// Verifies that the slots are held from the grant until the lease is disposed, and that the capacity is the one of the request.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_CountsTheHeldSlotsUntilTheLeaseIsDisposed()
	{
		// Arrange
		DeviceLease lease = await _observed.AcquireAsync(Request(capacity: 2, slots: 2), Ct);

		// Act
		NetTillerLeaseCounts held = Counts();
		await lease.DisposeAsync();
		NetTillerLeaseCounts released = Counts();

		// Assert
		Assert.Equal(1, held.Devices);
		Assert.Equal(2, held.HeldSlots);
		Assert.Equal(2, held.CapacitySlots);
		Assert.Equal(1, held.DevicesAtCapacity);
		Assert.Equal(1, held.Granted);
		Assert.Equal(0, released.Devices);
		Assert.Equal(0, released.HeldSlots);
	}

	/// <summary>
	/// Verifies that disposing the lease twice releases the coordinator's lease and the held slot once, so a double dispose cannot take another caller's slot out of the count.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_Twice_ReleasesOnce()
	{
		// Arrange
		DeviceLease first = await _observed.AcquireAsync(Request(), Ct);
		await using DeviceLease second = await _observed.AcquireAsync(Request(), Ct);

		// Act
		await first.DisposeAsync();
		await first.DisposeAsync();

		// Assert
		Assert.Equal(1, _inner.Releases);
		Assert.Equal(1, Counts().HeldSlots);
	}

	/// <summary>
	/// Verifies that the held slot is released even when the coordinator's release throws, and that the failure reaches the caller.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCoordinatorFailsToRelease_StillReleasesTheHeldSlot()
	{
		// Arrange
		_inner.Grant = request => new DeviceLease(request.Key, 1, 1, () => throw new InvalidOperationException("release failed"));
		DeviceLease lease = await _observed.AcquireAsync(Request(), Ct);

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(async () => await lease.DisposeAsync());

		// Assert
		Assert.Equal("release failed", failure.Message);
		Assert.Equal(0, Counts().HeldSlots);
	}

	/// <summary>
	/// Verifies that an acquisition that the coordinator does not complete at once is counted as a waiter until it is granted.
	/// </summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lease is handed to the caller, which disposes it.")]
	public async Task AcquireAsync_WhenTheCoordinatorWaits_CountsAWaiterUntilTheGrant()
	{
		// Arrange
		TaskCompletionSource<DeviceLease> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_inner.Acquire = (_, _) => new ValueTask<DeviceLease>(gate.Task);

		// Act
		ValueTask<DeviceLease> pending = _observed.AcquireAsync(Request(), Ct);
		long whileWaiting = Counts().Waiters;
		gate.SetResult(new DeviceLease("device-a:22", 1, 1, () => ValueTask.CompletedTask));
		await using DeviceLease lease = await pending;

		// Assert
		Assert.Equal(1, whileWaiting);
		Assert.Equal(0, Counts().Waiters);
		Assert.Equal(1, Counts().HeldSlots);
	}

	/// <summary>
	/// Verifies that a busy device is counted as a rejection and that the same exception reaches the caller, whether the coordinator throws at once or after a wait.
	/// </summary>
	/// <param name="atOnce">Whether the coordinator throws before it returns.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AcquireAsync_WhenTheDeviceStaysBusy_CountsTheRejection_AndRethrowsTheSameException(bool atOnce)
	{
		// Arrange
		DeviceBusyException busy = new("busy");
		_inner.Acquire = (_, _) => atOnce ? throw busy : ValueTask.FromException<DeviceLease>(busy);

		// Act
		DeviceBusyException thrown = await Assert.ThrowsAsync<DeviceBusyException>(async () => await _observed.AcquireAsync(Request(), Ct));

		// Assert
		Assert.Same(busy, thrown);
		NetTillerLeaseCounts counts = Counts();
		Assert.Equal(1, counts.BusyRejections);
		Assert.Equal(1, counts.BusyInWindow);
		Assert.Equal(0, counts.Waiters);
		Assert.Equal(0, counts.HeldSlots);
	}

	/// <summary>
	/// Verifies that another failure is not a busy rejection and reaches the caller unchanged.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenTheCoordinatorFailsOtherwise_CountsNoRejection()
	{
		// Arrange
		InvalidOperationException failure = new("store unavailable");
		_inner.Acquire = (_, _) => ValueTask.FromException<DeviceLease>(failure);

		// Act
		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () => await _observed.AcquireAsync(Request(), Ct));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(0, Counts().BusyRejections);
	}

	/// <summary>
	/// Verifies that a caller that cancels while it waits leaves no waiter behind and is no busy rejection.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenCancelledWhileWaiting_LeavesNoWaiterAndNoRejection()
	{
		// Arrange
		TaskCompletionSource<DeviceLease> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_inner.Acquire = (_, _) => new ValueTask<DeviceLease>(gate.Task);
		ValueTask<DeviceLease> pending = _observed.AcquireAsync(Request(), Ct);

		// Act
		gate.SetCanceled(Ct);
		await Assert.ThrowsAsync<TaskCanceledException>(async () => await pending);

		// Assert
		NetTillerLeaseCounts counts = Counts();
		Assert.Equal(0, counts.Waiters);
		Assert.Equal(0, counts.BusyRejections);
		Assert.Equal(0, counts.Granted);
	}

	/// <summary>
	/// Verifies that a lease that the coordinator reports lost is counted once, however often the token is signalled and whether or not the lease is disposed afterwards.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenTheLeaseIsLost_CountsTheLossOnce()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		_inner.Grant = request => new DeviceLease(request.Key, 1, 1, () => ValueTask.CompletedTask, lost.Token);
		DeviceLease lease = await _observed.AcquireAsync(Request(), Ct);

		// Act
		await lost.CancelAsync();
		await lost.CancelAsync();
		await lease.DisposeAsync();

		// Assert
		NetTillerLeaseCounts counts = Counts();
		Assert.Equal(1, counts.LostLeases);
		Assert.Equal(1, counts.LostInWindow);
		Assert.Equal(0, counts.HeldSlots);
	}

	/// <summary>
	/// Verifies that a lease that was disposed before the coordinator lost it is not a lost lease.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_BeforeTheLeaseIsLost_CountsNoLoss()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		_inner.Grant = request => new DeviceLease(request.Key, 1, 1, () => ValueTask.CompletedTask, lost.Token);
		DeviceLease lease = await _observed.AcquireAsync(Request(), Ct);

		// Act
		await lease.DisposeAsync();
		await lost.CancelAsync();

		// Assert
		Assert.Equal(0, Counts().LostLeases);
	}

	/// <summary>
	/// Verifies that a lease that is already lost when the caller receives it is counted.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithALeaseThatIsAlreadyLost_CountsTheLoss()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		await lost.CancelAsync();
		_inner.Grant = request => new DeviceLease(request.Key, 1, 1, () => ValueTask.CompletedTask, lost.Token);

		// Act
		await using DeviceLease lease = await _observed.AcquireAsync(Request(), Ct);

		// Assert
		Assert.Equal(1, Counts().LostLeases);
	}

	/// <summary>
	/// Verifies that a request that is not valid fails as the coordinator fails it, before the coordinator is asked, and counts nothing.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithAnInvalidRequest_Throws_AndCountsNothing()
	{
		// Arrange
		DeviceLeaseRequest invalid = Request(slots: 0);

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(async () => await _observed.AcquireAsync(invalid, Ct));

		// Assert
		Assert.Contains("Slots", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_inner.Requests);
		Assert.Equal(new NetTillerLeaseCounts(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, TimeSpan.Zero), Counts());
	}

	/// <summary>
	/// Verifies that a missing request is refused.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithoutARequest_Throws()
	{
		// Arrange, Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await _observed.AcquireAsync(null!, Ct));
	}

	/// <summary>
	/// Verifies, over the in-process coordinator, that a caller who waits for a busy device is a waiter until the slot is released, and that the slot then moves to it.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_OverTheInProcessCoordinator_CountsAWaiterUntilTheSlotMoves()
	{
		// Arrange
		ObservedDeviceLeaseCoordinator observed = new(new InProcessDeviceLeaseCoordinator(_time), _counters);
		DeviceLeaseRequest request = new() { Key = "device-a:22", Capacity = 1, WaitTimeout = Timeout.InfiniteTimeSpan };
		DeviceLease first = await observed.AcquireAsync(request, Ct);
		ValueTask<DeviceLease> second = observed.AcquireAsync(request, Ct);

		// Act
		NetTillerLeaseCounts waiting = Counts();
		await first.DisposeAsync();
		await using DeviceLease granted = await second;
		NetTillerLeaseCounts moved = Counts();

		// Assert
		Assert.Equal(1, waiting.Waiters);
		Assert.Equal(1, waiting.DevicesAtCapacity);
		Assert.Equal(0, moved.Waiters);
		Assert.Equal(1, moved.HeldSlots);
		Assert.Equal(2, moved.Granted);
	}

	/// <summary>
	/// Verifies, over the in-process coordinator, that a caller who does not wait for a busy device is a busy rejection and that the slot of the holder is untouched.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_OverTheInProcessCoordinator_CountsABusyRejection()
	{
		// Arrange
		ObservedDeviceLeaseCoordinator observed = new(new InProcessDeviceLeaseCoordinator(_time), _counters);
		DeviceLeaseRequest request = new() { Key = "device-a:22", Capacity = 1, WaitTimeout = TimeSpan.Zero };
		await using DeviceLease holder = await observed.AcquireAsync(request, Ct);

		// Act
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await observed.AcquireAsync(request, Ct));

		// Assert
		NetTillerLeaseCounts counts = Counts();
		Assert.Equal(1, counts.BusyRejections);
		Assert.Equal(1, counts.HeldSlots);
		Assert.Equal(0, counts.Waiters);
	}

	private sealed class FakeCoordinator : IDeviceLeaseCoordinator
	{
		private readonly List<DeviceLeaseRequest> _requests = [];

		private int _releases;

		public Func<DeviceLeaseRequest, CancellationToken, ValueTask<DeviceLease>>? Acquire { get; set; }

		public Func<DeviceLeaseRequest, DeviceLease>? Grant { get; set; }

		public IReadOnlyList<DeviceLeaseRequest> Requests => _requests;

		public int Releases => Volatile.Read(ref _releases);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lease is handed to the caller, which disposes it.")]
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
		{
			_requests.Add(request);
			if (Acquire is not null)
			{
				return Acquire(request, cancellationToken);
			}

			DeviceLease granted = Grant is null
				? new DeviceLease(request.Key, request.Slots, 1, () => ValueTask.CompletedTask)
				: Grant(request);
			return ValueTask.FromResult(new DeviceLease(
				granted.Key,
				granted.Slots,
				granted.FenceToken,
				async () =>
				{
					_ = Interlocked.Increment(ref _releases);
					await granted.DisposeAsync();
				},
				granted.LostToken));
		}
	}
}
