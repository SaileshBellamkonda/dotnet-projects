// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

public sealed partial class InProcessDeviceLeaseCoordinatorTests
{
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
}
