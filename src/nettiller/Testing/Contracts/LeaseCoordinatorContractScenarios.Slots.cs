// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <content>The scenarios about requests for several slots, which are granted together or not at all.</content>
public static partial class LeaseCoordinatorContractScenarios
{
	private static async Task TwoSlotsAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("transfer");

		DeviceLease transfer = await GrantAsync(harness, Request(key, capacity: 2, slots: 2), "the request for both slots", cancellationToken).ConfigureAwait(false);
		ContractCheck.Equal(2, transfer.Slots, "the slots of the lease for a request for two slots");
		_ = await BusyAsync(harness, Request(key, capacity: 2), "a request for one slot while a lease holds both", cancellationToken).ConfigureAwait(false);

		await transfer.DisposeAsync().ConfigureAwait(false);
		await transfer.DisposeAsync().ConfigureAwait(false);

		DeviceLease first = await GrantAsync(harness, Request(key, capacity: 2), "the first request after both slots were released", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable firstDisposal = first.ConfigureAwait(false);
		DeviceLease second = await GrantAsync(harness, Request(key, capacity: 2), "the second request after both slots were released", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable secondDisposal = second.ConfigureAwait(false);
		_ = await BusyAsync(harness, Request(key, capacity: 2), "a third request, which shows that the lease gave back two slots and not more", cancellationToken).ConfigureAwait(false);
	}

	private static async Task TwoSlotsOfThreeAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("three");

		DeviceLease transfer = await GrantAsync(harness, Request(key, capacity: 3, slots: 2), "the request for two of three slots", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable transferDisposal = transfer.ConfigureAwait(false);
		DeviceLease plain = await GrantAsync(harness, Request(key, capacity: 3), "the request for the third slot", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable plainDisposal = plain.ConfigureAwait(false);

		_ = await BusyAsync(harness, Request(key, capacity: 3), "a request when all three slots are held", cancellationToken).ConfigureAwait(false);
	}

	private static async Task TwoSlotsOfOneAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("one");

		DeviceLease transfer = await GrantAsync(harness, Request(key, capacity: 1, slots: 2), "the request for two slots of a device that has one", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable transferDisposal = transfer.ConfigureAwait(false);

		ContractCheck.Equal(1, transfer.Slots, "the slots of the lease for a request for more slots than the capacity");
		_ = await BusyAsync(harness, Request(key, capacity: 1), "a request while the one slot is held", cancellationToken).ConfigureAwait(false);
	}

	private static async Task NoHalfHoldAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("halfhold");
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		try
		{
			DeviceLease plainOne = await GrantAsync(harness, Request(key, capacity: 2), "the first request for one of two slots", cancellationToken).ConfigureAwait(false);
			DeviceLease plainTwo = await GrantAsync(harness, Request(key, capacity: 2), "the second request for one of two slots", cancellationToken).ConfigureAwait(false);
			Task<DeviceLease> firstTransfer = BeginAcquireAsync(harness, Request(key, capacity: 2, slots: 2, wait: Timeout.InfiniteTimeSpan), stop.Token);
			Task<DeviceLease> secondTransfer = BeginAcquireAsync(harness, Request(key, capacity: 2, slots: 2, wait: Timeout.InfiniteTimeSpan), stop.Token);
			await ExpectPendingAsync(harness, firstTransfer, "The first request for two slots while both are held", cancellationToken).ConfigureAwait(false);
			await ExpectPendingAsync(harness, secondTransfer, "The second request for two slots while both are held", cancellationToken).ConfigureAwait(false);

			await plainOne.DisposeAsync().ConfigureAwait(false);
			await plainTwo.DisposeAsync().ConfigureAwait(false);

			Task<DeviceLease> winner = await ContractCheck.CompletesWithinAsync(Task.WhenAny(firstTransfer, secondTransfer), Bound(harness), "the first request for two slots after both slots were released", cancellationToken).ConfigureAwait(false);
			Task<DeviceLease> other = ReferenceEquals(winner, firstTransfer) ? secondTransfer : firstTransfer;
			DeviceLease granted = await GrantedAsync(harness, winner, "the request for two slots that was answered first", cancellationToken).ConfigureAwait(false);
			ContractCheck.Equal(2, granted.Slots, "the slots of the lease that was granted first");
			ContractCheck.False(other.IsCompleted, "Both requests for two slots were answered although the device has two slots in all: each of them holds one slot and waits for the other's.");

			await granted.DisposeAsync().ConfigureAwait(false);

			DeviceLease second = await GrantedAsync(harness, other, "the request for two slots that waited for the pair", cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable secondDisposal = second.ConfigureAwait(false);
			ContractCheck.Equal(2, second.Slots, "the slots of the lease that was granted second");
		}
		finally
		{
			await stop.CancelAsync().ConfigureAwait(false);
		}
	}

	private static async Task TwoSlotsTimeoutAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		RequireClock(harness);
		string key = NewKey("pairtimeout");
		TimeSpan limit = Limit(harness);

		DeviceLease plainOne = await GrantAsync(harness, Request(key, capacity: 3), "the first request for one of three slots", cancellationToken).ConfigureAwait(false);
		DeviceLease plainTwo = await GrantAsync(harness, Request(key, capacity: 3), "the second request for one of three slots", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable plainTwoDisposal = plainTwo.ConfigureAwait(false);
		long begun = BeginMeasuringWait();
		Task<DeviceLease> transfer = BeginAcquireAsync(harness, Request(key, capacity: 3, slots: 2, wait: limit), cancellationToken);
		await ExpectPendingAsync(harness, transfer, "The request for two slots of which one is free", cancellationToken, limited: true).ConfigureAwait(false);
		await RunOutAsync(harness, transfer, limit).ConfigureAwait(false);

		_ = await BusyOfAsync(harness, transfer, "the request for two slots whose wait limit ran out", cancellationToken).ConfigureAwait(false);
		ExpectNotEndedBeforeHalfTheLimit(harness, begun, limit);
		DeviceLease third = await GrantAsync(harness, Request(key, capacity: 3), "a request for the third slot, which the failed request must have given back", cancellationToken).ConfigureAwait(false);
		await third.DisposeAsync().ConfigureAwait(false);
		await plainOne.DisposeAsync().ConfigureAwait(false);

		DeviceLease pair = await GrantAsync(harness, Request(key, capacity: 3, slots: 2), "a request for two slots after one holder was done (nothing of the failed request may be left)", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable pairDisposal = pair.ConfigureAwait(false);
		ContractCheck.Equal(2, pair.Slots, "the slots of the lease for the pair");
	}

	private static async Task TwoSlotsCancelAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("paircancel");
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		DeviceLease plainOne = await GrantAsync(harness, Request(key, capacity: 3), "the first request for one of three slots", cancellationToken).ConfigureAwait(false);
		DeviceLease plainTwo = await GrantAsync(harness, Request(key, capacity: 3), "the second request for one of three slots", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable plainTwoDisposal = plainTwo.ConfigureAwait(false);
		Task<DeviceLease> transfer = BeginAcquireAsync(harness, Request(key, capacity: 3, slots: 2, wait: Timeout.InfiniteTimeSpan), cancellation.Token);
		await ExpectPendingAsync(harness, transfer, "The request for two slots of which one is free", cancellationToken).ConfigureAwait(false);

		await cancellation.CancelAsync().ConfigureAwait(false);

		_ = await CancelledOfAsync(harness, transfer, "the request for two slots that the caller cancelled", cancellationToken).ConfigureAwait(false);
		DeviceLease third = await GrantAsync(harness, Request(key, capacity: 3), "a request for the third slot, which the cancelled request must have given back", cancellationToken).ConfigureAwait(false);
		await third.DisposeAsync().ConfigureAwait(false);
		await plainOne.DisposeAsync().ConfigureAwait(false);

		DeviceLease pair = await GrantAsync(harness, Request(key, capacity: 3, slots: 2), "a request for two slots after one holder was done (nothing of the cancelled request may be left)", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable pairDisposal = pair.ConfigureAwait(false);
		ContractCheck.Equal(2, pair.Slots, "the slots of the lease for the pair");
	}
}
