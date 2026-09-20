// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <content>The scenarios about the capacity of a key: how many holders, and which request fixes the capacity.</content>
public static partial class LeaseCoordinatorContractScenarios
{
	private static async Task FreeDeviceAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("free");

		DeviceLease lease = await GrantAsync(harness, Request(key), "a request for a free device", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable leaseDisposal = lease.ConfigureAwait(false);

		ContractCheck.True(string.Equals(key, lease.Key, StringComparison.OrdinalIgnoreCase), $"The lease is for the device '{lease.Key}', not for the device that was asked for ('{key}').");
		ContractCheck.Equal(1, lease.Slots, "the slots of the lease for a request for one slot");
	}

	private static async Task WaitsForReleaseAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("held");
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		try
		{
			DeviceLease holder = await GrantAsync(harness, Request(key), "the request for the only slot", cancellationToken).ConfigureAwait(false);
			Task<DeviceLease> waiter = BeginAcquireAsync(harness, Request(key, wait: Timeout.InfiniteTimeSpan), stop.Token);
			await ExpectPendingAsync(harness, waiter, "The request for the slot that is held", cancellationToken).ConfigureAwait(false);

			await holder.DisposeAsync().ConfigureAwait(false);

			DeviceLease granted = await GrantedAsync(harness, waiter, "the waiting request after the slot was released", cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable grantedDisposal = granted.ConfigureAwait(false);
		}
		finally
		{
			await stop.CancelAsync().ConfigureAwait(false);
		}
	}

	private static async Task CapacityTwoAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("two");

		DeviceLease first = await GrantAsync(harness, Request(key, capacity: 2), "the first request for two slots", cancellationToken).ConfigureAwait(false);
		DeviceLease second = await GrantAsync(harness, Request(key, capacity: 2), "the second request for two slots", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable secondDisposal = second.ConfigureAwait(false);
		_ = await BusyAsync(harness, Request(key, capacity: 2), "the third request for two slots", cancellationToken).ConfigureAwait(false);

		await first.DisposeAsync().ConfigureAwait(false);

		DeviceLease third = await GrantAsync(harness, Request(key, capacity: 2), "a request after one of two slots was released", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable thirdDisposal = third.ConfigureAwait(false);
	}

	private static async Task DifferentKeysAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceLease a = await GrantAsync(harness, Request(NewKey("sw01")), "the request for the first device", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable aDisposal = a.ConfigureAwait(false);
		DeviceLease b = await GrantAsync(harness, Request(NewKey("sw01-alt")), "the request for a device on another port", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable bDisposal = b.ConfigureAwait(false);
		DeviceLease c = await GrantAsync(harness, Request(NewKey("sw02")), "the request for a second device", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable cDisposal = c.ConfigureAwait(false);
		DeviceLease d = await GrantAsync(harness, Request(NewKey("cmdb")), "the request for a device that has an identity of its own", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable dDisposal = d.ConfigureAwait(false);
	}

	private static async Task KeyCaseAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("sw01");

		DeviceLease first = await GrantAsync(harness, Request(key), "the request for the device", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable firstDisposal = first.ConfigureAwait(false);

		_ = await BusyAsync(harness, Request(key.ToUpperInvariant()), "the request for the same device with the key in upper case", cancellationToken).ConfigureAwait(false);
	}

	private static async Task FirstCapacityAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("first");

		DeviceLease first = await GrantAsync(harness, Request(key, capacity: 1), "the first request, which fixes the capacity", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable firstDisposal = first.ConfigureAwait(false);

		_ = await BusyAsync(harness, Request(key, capacity: 5), "a request for a larger capacity while the key is held", cancellationToken).ConfigureAwait(false);
	}

	private static async Task NewCapacityAfterReleaseAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("again");

		DeviceLease first = await GrantAsync(harness, Request(key, capacity: 1), "the first request, with a capacity of one", cancellationToken).ConfigureAwait(false);
		await first.DisposeAsync().ConfigureAwait(false);

		DeviceLease a = await GrantAsync(harness, Request(key, capacity: 3), "the first request for three slots after the release", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable aDisposal = a.ConfigureAwait(false);
		DeviceLease b = await GrantAsync(harness, Request(key, capacity: 3), "the second request for three slots after the release", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable bDisposal = b.ConfigureAwait(false);
		DeviceLease c = await GrantAsync(harness, Request(key, capacity: 3), "the third request for three slots after the release", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable cDisposal = c.ConfigureAwait(false);
		_ = await BusyAsync(harness, Request(key, capacity: 3), "the fourth request for three slots", cancellationToken).ConfigureAwait(false);
	}
}
