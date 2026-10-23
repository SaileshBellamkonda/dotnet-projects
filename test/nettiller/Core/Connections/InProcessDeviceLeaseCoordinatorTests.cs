// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="InProcessDeviceLeaseCoordinator"/>: capacity, bounded waiting, several slots, fencing, release, and cleanup.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InProcessDeviceLeaseCoordinatorTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceLeaseRequest Request(string key = "sw01:22", int capacity = 1, TimeSpan? wait = null, int slots = 1) =>
		new() { Key = key, Capacity = capacity, WaitTimeout = wait ?? TimeSpan.FromSeconds(30), Slots = slots };

	private InProcessDeviceLeaseCoordinator NewCoordinator() => new(_time);

	#region Capacity

	/// <summary>
	/// Verifies that a free device grants a slot at once.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_OnAFreeDevice_GrantsASlotImmediately()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();

		// Act
		await using DeviceLease lease = await coordinator.AcquireAsync(Request(), Ct);

		// Assert
		Assert.Equal(1, coordinator.TrackedKeyCount);
		Assert.Equal("sw01:22", lease.Key);
		Assert.Equal(1, lease.Slots);
	}

	/// <summary>
	/// Verifies that a second caller waits while the only slot is held, and proceeds as soon as it is released.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenTheSlotIsHeld_WaitsUntilItIsReleased()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease first = await coordinator.AcquireAsync(Request(), Ct);
		ValueTask<DeviceLease> second = coordinator.AcquireAsync(Request(), Ct);
		Assert.False(second.IsCompleted);

		// Act
		await first.DisposeAsync();
		await using DeviceLease lease = await second;

		// Assert
		Assert.Equal(1, coordinator.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that the capacity allows that many simultaneous holders and blocks the next one.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithCapacityTwo_AllowsTwoHoldersAndBlocksTheThird()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease a = await coordinator.AcquireAsync(Request(capacity: 2), Ct);
		await using DeviceLease b = await coordinator.AcquireAsync(Request(capacity: 2), Ct);

		// Act
		ValueTask<DeviceLease> third = coordinator.AcquireAsync(Request(capacity: 2), Ct);

		// Assert
		Assert.False(third.IsCompleted);
		await a.DisposeAsync();
		await using DeviceLease lease = await third;
	}

	/// <summary>
	/// Verifies that different keys do not block each other.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_ForDifferentKeys_DoesNotBlock()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();

		// Act
		await using DeviceLease a = await coordinator.AcquireAsync(Request("sw01:22", wait: TimeSpan.Zero), Ct);
		await using DeviceLease b = await coordinator.AcquireAsync(Request("sw01:2222", wait: TimeSpan.Zero), Ct);
		await using DeviceLease c = await coordinator.AcquireAsync(Request("sw02:22", wait: TimeSpan.Zero), Ct);
		await using DeviceLease d = await coordinator.AcquireAsync(Request("cmdb-4711", wait: TimeSpan.Zero), Ct);

		// Assert
		Assert.Equal(4, coordinator.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that keys are compared ignoring case and surrounding whitespace, so one device cannot be opened twice by spelling.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_ForTheSameKeyInDifferentCase_SharesOneSlot()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		await using DeviceLease first = await coordinator.AcquireAsync(Request("SW01.example.com:22", wait: TimeSpan.Zero), Ct);

		// Act and Assert
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(" sw01.EXAMPLE.com:22 ", wait: TimeSpan.Zero), Ct));
	}

	/// <summary>
	/// Verifies that the first request for a key fixes the capacity while sessions hold the entry: a later request with another capacity gets no more slots.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhileTheEntryExists_KeepsTheCapacityOfTheFirstRequest()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		await using DeviceLease first = await coordinator.AcquireAsync(Request(capacity: 1, wait: TimeSpan.Zero), Ct);

		// Act and Assert
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(capacity: 5, wait: TimeSpan.Zero), Ct));
	}

	/// <summary>
	/// Verifies that a new entry after cleanup takes the capacity of its own creator.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_AfterCleanup_UsesTheNewCallersCapacity()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		await using (await coordinator.AcquireAsync(Request(capacity: 1, wait: TimeSpan.Zero), Ct))
		{
		}

		// Act
		await using DeviceLease a = await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero), Ct);
		await using DeviceLease b = await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero), Ct);
		await using DeviceLease c = await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero), Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero), Ct));
	}

	#endregion

	#region Timeout and cancellation

	/// <summary>
	/// Verifies that waiting is bounded by the time provider: when the fake clock reaches the limit the wait fails with a busy error that names the key.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenNoSlotFreesUpInTime_ThrowsDeviceBusyException()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		await using DeviceLease first = await coordinator.AcquireAsync(Request(), Ct);
		ValueTask<DeviceLease> second = coordinator.AcquireAsync(Request(wait: TimeSpan.FromSeconds(5)), Ct);
		Assert.False(second.IsCompleted);

		// Act
		_time.Advance(TimeSpan.FromSeconds(4));
		Assert.False(second.IsCompleted);
		_time.Advance(TimeSpan.FromSeconds(1));

		// Assert
		DeviceBusyException exception = await Assert.ThrowsAsync<DeviceBusyException>(async () => await second);
		Assert.Contains("sw01:22", exception.Message, StringComparison.Ordinal);
		Assert.Contains("5 seconds", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a zero limit fails at once when the slot is taken, without waiting, and says nothing about waiting.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithZeroTimeoutAndTakenSlot_ThrowsDeviceBusyException()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		await using DeviceLease first = await coordinator.AcquireAsync(Request(wait: TimeSpan.Zero), Ct);

		// Act
		DeviceBusyException exception = await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(wait: TimeSpan.Zero), Ct));

		// Assert
		Assert.DoesNotContain("Gave up waiting", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an infinite limit waits until the slot is released, however much time passes.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithInfiniteTimeout_WaitsUntilRelease()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease first = await coordinator.AcquireAsync(Request(wait: Timeout.InfiniteTimeSpan), Ct);
		ValueTask<DeviceLease> second = coordinator.AcquireAsync(Request(wait: Timeout.InfiniteTimeSpan), Ct);

		// Act
		_time.Advance(TimeSpan.FromDays(1));
		Assert.False(second.IsCompleted);
		await first.DisposeAsync();

		// Assert
		await using DeviceLease lease = await second;
	}

	/// <summary>
	/// Verifies that cancelling the caller's token is reported as a cancellation, not as a busy device, and that the cancelled caller leaves no entry behind.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenTheCallerCancels_ThrowsOperationCanceledExceptionAndHoldsNothing()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease first = await coordinator.AcquireAsync(Request(), Ct);
		using CancellationTokenSource cancellation = new();
		ValueTask<DeviceLease> second = coordinator.AcquireAsync(Request(), cancellation.Token);

		// Act
		await cancellation.CancelAsync();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await second);
		await first.DisposeAsync();
		Assert.Equal(0, coordinator.TrackedKeyCount);
		await using DeviceLease again = await coordinator.AcquireAsync(Request(wait: TimeSpan.Zero), Ct);
	}

	/// <summary>
	/// Verifies that a token that is already cancelled fails before any slot is taken.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithCancelledToken_ThrowsWithoutTakingASlot()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act and Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await coordinator.AcquireAsync(Request(wait: TimeSpan.FromSeconds(1)), cancellation.Token));
		Assert.Equal(0, coordinator.TrackedKeyCount);
	}

	#endregion

	#region Several slots

	/// <summary>
	/// Verifies that an acquisition of two slots takes both of them: a plain caller is refused while it holds them, and gets a slot once the lease is disposed, which gives both back.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithTwoSlots_HoldsBothUntilTheLeaseIsDisposed()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease transfer = await coordinator.AcquireAsync(Request(capacity: 2, wait: TimeSpan.Zero, slots: 2), Ct);

		// Act
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(capacity: 2, wait: TimeSpan.Zero), Ct));
		await transfer.DisposeAsync();
		await transfer.DisposeAsync();
		await using DeviceLease first = await coordinator.AcquireAsync(Request(capacity: 2, wait: TimeSpan.Zero), Ct);
		await using DeviceLease second = await coordinator.AcquireAsync(Request(capacity: 2, wait: TimeSpan.Zero), Ct);

		// Assert
		Assert.Equal(2, transfer.Slots);
		Assert.Contains("sw01:22", busy.Message, StringComparison.Ordinal);
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(capacity: 2, wait: TimeSpan.Zero), Ct));
	}

	/// <summary>
	/// Verifies that an acquisition of two slots on a device with capacity three leaves the third for another caller.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithTwoSlotsOnACapacityOfThree_LeavesOneSlotFree()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		await using DeviceLease transfer = await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero, slots: 2), Ct);

		// Act
		await using DeviceLease plain = await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero), Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero), Ct));
	}

	/// <summary>
	/// Verifies that an acquisition of two slots on a device with one slot takes that one at once and never waits for a slot that cannot exist (the first caller decides the capacity); the lease says how many it holds.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithTwoSlotsOnACapacityOfOne_TakesTheOneSlotWithoutWaiting()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();

		// Act
		await using DeviceLease transfer = await coordinator.AcquireAsync(Request(capacity: 1, wait: TimeSpan.Zero, slots: 2), Ct);

		// Assert
		Assert.Equal(1, transfer.Slots);
		Assert.Equal(1, coordinator.TrackedKeyCount);
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(capacity: 1, wait: TimeSpan.Zero), Ct));
	}

	/// <summary>
	/// Verifies that two acquisitions of two slots cannot each hold one slot and wait for the other's: with both slots held by plain callers that are released one after the other,
	/// the first acquisition gets both, and the second waits for the whole pair until the first is done. Without the turn the first freed slot would go to the first acquisition and the second to
	/// the second one, and neither would ever complete.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithTwoSlotsCalledTwice_NeverLetsEachHoldOneSlotAndWaitForTheOther()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease plainOne = await coordinator.AcquireAsync(Request(capacity: 2, wait: Timeout.InfiniteTimeSpan), Ct);
		DeviceLease plainTwo = await coordinator.AcquireAsync(Request(capacity: 2, wait: Timeout.InfiniteTimeSpan), Ct);
		Task<DeviceLease> firstTransfer = coordinator.AcquireAsync(Request(capacity: 2, wait: Timeout.InfiniteTimeSpan, slots: 2), Ct).AsTask();
		Task<DeviceLease> secondTransfer = coordinator.AcquireAsync(Request(capacity: 2, wait: Timeout.InfiniteTimeSpan, slots: 2), Ct).AsTask();

		// Act
		await plainOne.DisposeAsync();
		await plainTwo.DisposeAsync();
		DeviceLease first = await firstTransfer.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.False(secondTransfer.IsCompleted);
		await first.DisposeAsync();
		await using DeviceLease second = await secondTransfer.WaitAsync(TimeSpan.FromSeconds(30), Ct);
	}

	/// <summary>
	/// Verifies that the wait limit covers the whole acquisition and that what it took is given back when the limit ends: on a device with three slots two plain callers hold two, an acquisition of two takes
	/// the third and gives up when the fake clock reaches its limit. The plain callers keep the entry alive, so a slot or the turn that was not given back would still be missing afterwards: a plain
	/// caller gets the third slot again at once, and after one of the plain callers is done an acquisition of two gets its pair at once (it cannot wait, so a turn that stayed taken would refuse it).
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithTwoSlotsWhenTheSecondSlotDoesNotFreeUpInTime_ThrowsBusyAndGivesBackTheSlotAndTheTurn()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease plainOne = await coordinator.AcquireAsync(Request(capacity: 3), Ct);
		await using DeviceLease plainTwo = await coordinator.AcquireAsync(Request(capacity: 3), Ct);
		Task<DeviceLease> transfer = coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.FromSeconds(5), slots: 2), Ct).AsTask();

		// Act
		Assert.False(transfer.IsCompleted);
		_time.Advance(TimeSpan.FromSeconds(5));

		// Assert
		DeviceBusyException exception = await Assert.ThrowsAsync<DeviceBusyException>(() => transfer.WaitAsync(TimeSpan.FromSeconds(30), Ct));
		Assert.Contains("2 of its 3", exception.Message, StringComparison.Ordinal);
		await using (await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero), Ct))
		{
			// The slot the acquisition had taken is free again.
		}

		await plainOne.DisposeAsync();
		await using DeviceLease pair = await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero, slots: 2), Ct);
	}

	/// <summary>
	/// Verifies that an acquisition of two slots that is cancelled while it waits for the second one is reported as a cancellation and gives back what it took, on a device with three slots that
	/// two plain callers keep alive: a plain caller gets the third slot again at once, and after one of the plain callers is done an acquisition of two gets its pair at once, which needs the turn back.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithTwoSlotsWhenTheCallerCancelsWhileWaiting_ThrowsCancelledAndGivesBackTheSlotAndTheTurn()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease plainOne = await coordinator.AcquireAsync(Request(capacity: 3), Ct);
		await using DeviceLease plainTwo = await coordinator.AcquireAsync(Request(capacity: 3), Ct);
		using CancellationTokenSource cancellation = new();
		Task<DeviceLease> transfer = coordinator.AcquireAsync(Request(capacity: 3, wait: Timeout.InfiniteTimeSpan, slots: 2), cancellation.Token).AsTask();
		Assert.False(transfer.IsCompleted);

		// Act
		await cancellation.CancelAsync();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transfer.WaitAsync(TimeSpan.FromSeconds(30), Ct));
		await using (await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero), Ct))
		{
			// The slot the acquisition had taken is free again.
		}

		await plainOne.DisposeAsync();
		await using DeviceLease pair = await coordinator.AcquireAsync(Request(capacity: 3, wait: TimeSpan.Zero, slots: 2), Ct);
	}

	#endregion

	#region Fencing and the lost token

	/// <summary>
	/// Verifies that the fencing token increases with every grant for a key, also after the slot was released and the entry was removed, and that it never repeats across keys.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_EveryGrant_GetsAGreaterFenceTokenThanTheOneBefore()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		List<long> tokens = [];

		// Act
		for (int round = 0; round < 5; round++)
		{
			await using DeviceLease same = await coordinator.AcquireAsync(Request("sw01:22", wait: TimeSpan.Zero), Ct);
			tokens.Add(same.FenceToken);
			await using DeviceLease other = await coordinator.AcquireAsync(Request("sw02:22", wait: TimeSpan.Zero), Ct);
			tokens.Add(other.FenceToken);
		}

		// Assert
		Assert.Equal(tokens.Order(), tokens);
		Assert.Equal(tokens.Count, tokens.Distinct().Count());
	}

	/// <summary>
	/// Verifies that the fencing tokens of concurrent grants are unique and that, per key, a later grant has a greater token.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_ConcurrentGrants_GetUniqueFenceTokens()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = new();
		const int CALLERS = 32;

		// Act
		DeviceLease[] leases = await Task.WhenAll(Enumerable.Range(0, CALLERS).Select(index =>
			coordinator.AcquireAsync(Request($"sw{index:D2}:22", wait: TimeSpan.Zero), Ct).AsTask()));

		// Assert
		Assert.Equal(CALLERS, leases.Select(static lease => lease.FenceToken).Distinct().Count());
		foreach (DeviceLease lease in leases)
		{
			await lease.DisposeAsync();
		}
	}

	/// <summary>
	/// Verifies that the lost token of an in-process lease never fires, before and after the lease is released, and cannot be cancelled by anyone.
	/// </summary>
	[Fact]
	public async Task Lease_LostToken_NeverFires()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease lease = await coordinator.AcquireAsync(Request(), Ct);

		// Act
		bool beforeRelease = lease.LostToken.IsCancellationRequested;
		await lease.DisposeAsync();

		// Assert
		Assert.False(beforeRelease);
		Assert.False(lease.LostToken.IsCancellationRequested);
		Assert.False(lease.LostToken.CanBeCanceled);
	}

	/// <summary>
	/// Verifies that the time-to-live and the failure policy of a request change nothing in-process: the grant is the same and nothing expires.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_IgnoresTheTtlAndTheFailurePolicy()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLeaseRequest request = Request(wait: TimeSpan.Zero) with { Ttl = TimeSpan.FromMilliseconds(1), FailurePolicy = DeviceLeaseFailurePolicy.FailOpen };

		// Act
		await using DeviceLease lease = await coordinator.AcquireAsync(request, Ct);
		_time.Advance(TimeSpan.FromHours(1));

		// Assert
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(wait: TimeSpan.Zero), Ct));
	}

	#endregion

	#region Release and cleanup

	/// <summary>
	/// Verifies that disposing a lease twice releases the slot only once, so the second holder keeps its slot.
	/// </summary>
	[Fact]
	public async Task Lease_DisposedTwice_ReleasesOnlyOnce()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease first = await coordinator.AcquireAsync(Request(wait: TimeSpan.Zero), Ct);
		await first.DisposeAsync();
		await using DeviceLease second = await coordinator.AcquireAsync(Request(wait: TimeSpan.Zero), Ct);

		// Act
		await first.DisposeAsync();

		// Assert: the double dispose must not have freed the second holder's slot.
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(wait: TimeSpan.Zero), Ct));
	}

	/// <summary>
	/// Verifies that a lease disposed from many threads at once releases its slots once.
	/// </summary>
	[Fact]
	public async Task Lease_DisposedConcurrently_ReleasesOnlyOnce()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease first = await coordinator.AcquireAsync(Request(capacity: 2, wait: TimeSpan.Zero), Ct);
		await using DeviceLease second = await coordinator.AcquireAsync(Request(capacity: 2, wait: TimeSpan.Zero), Ct);

		// Act
		await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(async () => await first.DisposeAsync(), Ct)));

		// Assert: one slot came back, not more.
		await using DeviceLease third = await coordinator.AcquireAsync(Request(capacity: 2, wait: TimeSpan.Zero), Ct);
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(capacity: 2, wait: TimeSpan.Zero), Ct));
	}

	/// <summary>
	/// Verifies that the table is empty again once every lease is released, so it cannot grow without bound.
	/// </summary>
	[Fact]
	public async Task Release_OfTheLastLease_RemovesTheKeyEntry()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		for (int index = 0; index < 50; index++)
		{
			await using DeviceLease lease = await coordinator.AcquireAsync(Request($"sw{index:D2}:22", wait: TimeSpan.Zero), Ct);
		}

		// Act and Assert
		Assert.Equal(0, coordinator.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that an entry stays while another caller still holds it after a waiter gave up, and is removed when the holder is done.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenAWaiterTimesOut_KeepsTheEntryWhileTheHolderRemains()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLease holder = await coordinator.AcquireAsync(Request(), Ct);
		ValueTask<DeviceLease> waiter = coordinator.AcquireAsync(Request(wait: TimeSpan.FromSeconds(1)), Ct);

		// Act
		_time.Advance(TimeSpan.FromSeconds(1));
		await Assert.ThrowsAsync<DeviceBusyException>(async () => await waiter);
		int whileHeld = coordinator.TrackedKeyCount;
		await holder.DisposeAsync();

		// Assert
		Assert.Equal(1, whileHeld);
		Assert.Equal(0, coordinator.TrackedKeyCount);
	}

	#endregion

	#region Argument validation

	/// <summary>
	/// Verifies that a null request is refused.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithNullRequest_Throws()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await coordinator.AcquireAsync(null!, Ct));
	}

	/// <summary>
	/// Verifies that an invalid request is refused before anything is taken, with every problem in one message that does not repeat the key.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithAnInvalidRequest_ThrowsWithEveryProblemAndTakesNothing()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = NewCoordinator();
		DeviceLeaseRequest request = new() { Key = " ", Capacity = 0, Slots = 0, WaitTimeout = TimeSpan.FromSeconds(-2), Ttl = TimeSpan.Zero, FailurePolicy = (DeviceLeaseFailurePolicy)7 };

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(async () => await coordinator.AcquireAsync(request, Ct));

		// Assert
		Assert.Contains("Key", exception.Message, StringComparison.Ordinal);
		Assert.Contains("Slots", exception.Message, StringComparison.Ordinal);
		Assert.Contains("Capacity", exception.Message, StringComparison.Ordinal);
		Assert.Contains("WaitTimeout", exception.Message, StringComparison.Ordinal);
		Assert.Contains("Ttl", exception.Message, StringComparison.Ordinal);
		Assert.Contains("FailurePolicy", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, coordinator.TrackedKeyCount);
	}

	#endregion
}
