// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

public sealed partial class StoreBackedDeviceLeaseCoordinatorTests
{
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
}
