// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <content>The scenarios about waiting: the wait limit, no wait, an infinite wait, and cancellation.</content>
public static partial class LeaseCoordinatorContractScenarios
{
	private static async Task TimeoutAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		RequireClock(harness);
		string key = NewKey("timeout");
		TimeSpan limit = Limit(harness);

		DeviceLease holder = await GrantAsync(harness, Request(key), "the request for the only slot", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable holderDisposal = holder.ConfigureAwait(false);
		long begun = BeginMeasuringWait();
		Task<DeviceLease> waiter = BeginAcquireAsync(harness, Request(key, wait: limit), cancellationToken);
		await ExpectPendingAsync(harness, waiter, "The request for the slot that is held", cancellationToken, limited: true).ConfigureAwait(false);

		if (!harness.Capabilities.WaitsInRealTime)
		{
			Clock(harness).Advance(limit / 2);
			await Task.Yield();
			ContractCheck.False(waiter.IsCompleted, "The request gave up at half of its wait limit.");
		}

		await RunOutAsync(harness, waiter, limit).ConfigureAwait(false);

		_ = await BusyOfAsync(harness, waiter, "the request whose wait limit ran out", cancellationToken).ConfigureAwait(false);
		ExpectNotEndedBeforeHalfTheLimit(harness, begun, limit);
	}

	private static async Task ZeroTimeoutAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("zero");

		DeviceLease holder = await GrantAsync(harness, Request(key, wait: TimeSpan.Zero), "the request for the only slot", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable holderDisposal = holder.ConfigureAwait(false);

		_ = await BusyAsync(harness, Request(key, wait: TimeSpan.Zero), "the request with no wait limit for a slot that is taken", cancellationToken).ConfigureAwait(false);
	}

	private static async Task InfiniteTimeoutAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		RequireClock(harness);
		string key = NewKey("infinite");
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		try
		{
			DeviceLease holder = await GrantAsync(harness, Request(key), "the request for the only slot", cancellationToken).ConfigureAwait(false);
			Task<DeviceLease> waiter = BeginAcquireAsync(harness, Request(key, wait: Timeout.InfiniteTimeSpan), stop.Token);

			await ElapseAsync(harness, TimeSpan.FromDays(1), _realLimit, cancellationToken).ConfigureAwait(false);
			ContractCheck.False(waiter.IsCompleted, "The request with an infinite wait limit was answered although no slot was released.");

			await holder.DisposeAsync().ConfigureAwait(false);

			DeviceLease granted = await GrantedAsync(harness, waiter, "the request with an infinite wait limit after the slot was released", cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable grantedDisposal = granted.ConfigureAwait(false);
		}
		finally
		{
			await stop.CancelAsync().ConfigureAwait(false);
		}
	}

	private static async Task CancelWhileWaitingAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("cancel");
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		DeviceLease holder = await GrantAsync(harness, Request(key), "the request for the only slot", cancellationToken).ConfigureAwait(false);
		Task<DeviceLease> waiter = BeginAcquireAsync(harness, Request(key, wait: Timeout.InfiniteTimeSpan), cancellation.Token);
		await ExpectPendingAsync(harness, waiter, "The request for the slot that is held", cancellationToken).ConfigureAwait(false);

		await cancellation.CancelAsync().ConfigureAwait(false);

		_ = await CancelledOfAsync(harness, waiter, "the request that the caller cancelled", cancellationToken).ConfigureAwait(false);
		await holder.DisposeAsync().ConfigureAwait(false);

		DeviceLease again = await GrantAsync(harness, Request(key), "a request after the cancelled one and the release (the cancelled request must not hold the slot)", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable againDisposal = again.ConfigureAwait(false);
	}

	private static async Task CancelledTokenAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("precancelled");
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync().ConfigureAwait(false);

		_ = await CancelledOfAsync(harness, BeginAcquireAsync(harness, Request(key, wait: Limit(harness)), cancellation.Token), "the request with a token that was cancelled before the call", cancellationToken).ConfigureAwait(false);

		DeviceLease again = await GrantAsync(harness, Request(key), "a request after the one with the cancelled token (that request must not hold the slot)", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable againDisposal = again.ConfigureAwait(false);
	}

	private static async Task WaiterTimesOutAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		RequireClock(harness);
		string key = NewKey("waiter");
		TimeSpan limit = Limit(harness);

		DeviceLease holder = await GrantAsync(harness, Request(key), "the request for the only slot", cancellationToken).ConfigureAwait(false);
		long begun = BeginMeasuringWait();
		Task<DeviceLease> waiter = BeginAcquireAsync(harness, Request(key, wait: limit), cancellationToken);
		await ExpectPendingAsync(harness, waiter, "The request for the slot that is held", cancellationToken, limited: true).ConfigureAwait(false);
		await RunOutAsync(harness, waiter, limit).ConfigureAwait(false);
		_ = await BusyOfAsync(harness, waiter, "the request whose wait limit ran out", cancellationToken).ConfigureAwait(false);
		ExpectNotEndedBeforeHalfTheLimit(harness, begun, limit);

		_ = await BusyAsync(harness, Request(key), "a request after the waiter gave up, while the holder still holds its slot", cancellationToken).ConfigureAwait(false);
		await holder.DisposeAsync().ConfigureAwait(false);

		DeviceLease again = await GrantAsync(harness, Request(key), "a request after the holder released its slot", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable againDisposal = again.ConfigureAwait(false);
	}
}
