// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

public sealed partial class StoreBackedDeviceLeaseCoordinatorTests
{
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
}
