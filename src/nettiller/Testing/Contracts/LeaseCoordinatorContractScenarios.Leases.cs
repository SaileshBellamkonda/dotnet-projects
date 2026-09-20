// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <content>The scenarios about the lease itself: its fencing token, the optional behaviours, its release, and the arguments of a request.</content>
public static partial class LeaseCoordinatorContractScenarios
{
	private static async Task FenceIncreasesAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string first = NewKey("fence-a");
		string second = NewKey("fence-b");
		List<long> tokensOfFirst = [];
		List<long> tokensOfSecond = [];

		for (int round = 0; round < 5; round++)
		{
			DeviceLease a = await GrantAsync(harness, Request(first), "a request for the first device", cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable aDisposal = a.ConfigureAwait(false);
			tokensOfFirst.Add(a.FenceToken);
			DeviceLease b = await GrantAsync(harness, Request(second), "a request for the second device", cancellationToken).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable bDisposal = b.ConfigureAwait(false);
			tokensOfSecond.Add(b.FenceToken);
		}

		AssertIncreasing(tokensOfFirst);
		AssertIncreasing(tokensOfSecond);
	}

	private static void AssertIncreasing(List<long> tokens)
	{
		for (int index = 1; index < tokens.Count; index++)
		{
			ContractCheck.True(tokens[index] > tokens[index - 1], $"Grant {index + 1} for a device got the fencing token {tokens[index]}, which is not greater than the token {tokens[index - 1]} of the grant before it.");
		}
	}

	private static async Task FenceUniqueAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("fence-c");
		DeviceLease[] leases;

		try
		{
			leases = await ContractCheck.CompletesWithinAsync(
				Task.WhenAll(Enumerable.Range(0, CONCURRENT_CALLERS).Select(_ => Task.Run(() => BeginAcquireAsync(harness, Request(key, capacity: CONCURRENT_CALLERS), cancellationToken), cancellationToken))),
				Bound(harness),
				"the concurrent requests for one key",
				cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceBusyException busy)
		{
			throw new ContractViolationException($"The coordinator reported the device busy for one of {CONCURRENT_CALLERS} concurrent requests, although the capacity is {CONCURRENT_CALLERS}.", busy);
		}

		try
		{
			ContractCheck.Equal(CONCURRENT_CALLERS, leases.Select(static lease => lease.FenceToken).Distinct().Count(), "the number of different fencing tokens among the concurrent grants");
		}
		finally
		{
			foreach (DeviceLease lease in leases)
			{
				await lease.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	private static async Task TtlAndPolicyAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("ttl");
		DeviceLeaseRequest request = Request(key) with { Ttl = TimeSpan.FromMinutes(30), FailurePolicy = DeviceLeaseFailurePolicy.FailOpen };

		DeviceLease lease = await GrantAsync(harness, request, "the request with a time-to-live and a failure policy", cancellationToken).ConfigureAwait(false);
		ContractCheck.Equal(1, lease.Slots, "the slots of the lease");
		await lease.DisposeAsync().ConfigureAwait(false);

		DeviceLease again = await GrantAsync(harness, request, "the same request after the lease was released", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable againDisposal = again.ConfigureAwait(false);
	}

	private static async Task IgnoredTtlAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(!harness.Capabilities.HonoursTtl, "The coordinator honours the time-to-live: when a lease lapses is the contract of that coordinator.");
		RequireClock(harness);
		string key = NewKey("shortttl");

		DeviceLease lease = await GrantAsync(harness, Request(key) with { Ttl = TimeSpan.FromMilliseconds(1) }, "the request with a time-to-live of a millisecond", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable leaseDisposal = lease.ConfigureAwait(false);

		await ElapseAsync(harness, TimeSpan.FromHours(1), TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);

		_ = await BusyAsync(harness, Request(key), "a request after the time-to-live of the held lease had passed", cancellationToken).ConfigureAwait(false);
	}

	private static async Task IgnoredPolicyAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(!harness.Capabilities.HonoursFailurePolicy, "The coordinator acts on the failure policy: what it does with each policy is the contract of that coordinator.");
		string key = NewKey("policy");

		DeviceLease holder = await GrantAsync(harness, Request(key) with { FailurePolicy = DeviceLeaseFailurePolicy.FailOpen }, "the request with the policy that fails open", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Request(key) with { FailurePolicy = DeviceLeaseFailurePolicy.FailClosed }, "the request with the policy that fails closed while the slot is held", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Request(key) with { FailurePolicy = DeviceLeaseFailurePolicy.FailOpen }, "the request with the policy that fails open while the slot is held", cancellationToken).ConfigureAwait(false);

		await holder.DisposeAsync().ConfigureAwait(false);

		DeviceLease again = await GrantAsync(harness, Request(key) with { FailurePolicy = DeviceLeaseFailurePolicy.FailClosed }, "the request with the policy that fails closed after the release", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable againDisposal = again.ConfigureAwait(false);
	}

	private static async Task LostTokenAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(!harness.Capabilities.CanLoseLease, "The coordinator can lose a lease: when the lost token fires is the contract of that coordinator.");
		RequireClock(harness);
		string key = NewKey("lost");

		DeviceLease lease = await GrantAsync(harness, Request(key), "the request for a lease that cannot be lost", cancellationToken).ConfigureAwait(false);
		ContractCheck.False(lease.LostToken.IsCancellationRequested, "The lost token was cancelled as the lease was granted.");

		await ElapseAsync(harness, TimeSpan.FromHours(1), TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
		ContractCheck.False(lease.LostToken.IsCancellationRequested, "The lost token was cancelled while the lease was held.");

		await lease.DisposeAsync().ConfigureAwait(false);
		ContractCheck.False(lease.LostToken.IsCancellationRequested, "The lost token was cancelled when the lease was released.");
	}

	private static async Task DisposeTwiceAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("twice");

		DeviceLease first = await GrantAsync(harness, Request(key), "the request for the only slot", cancellationToken).ConfigureAwait(false);
		await first.DisposeAsync().ConfigureAwait(false);
		DeviceLease second = await GrantAsync(harness, Request(key), "the request after the first lease was released", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable secondDisposal = second.ConfigureAwait(false);

		await first.DisposeAsync().ConfigureAwait(false);

		_ = await BusyAsync(harness, Request(key), "a request after the first lease was disposed a second time (that must not free the slot of the second lease)", cancellationToken).ConfigureAwait(false);
	}

	private static async Task DisposeConcurrentlyAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("concurrent");

		DeviceLease first = await GrantAsync(harness, Request(key, capacity: 2), "the first request for one of two slots", cancellationToken).ConfigureAwait(false);
		DeviceLease second = await GrantAsync(harness, Request(key, capacity: 2), "the second request for one of two slots", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable secondDisposal = second.ConfigureAwait(false);

		await ContractCheck.CompletesWithinAsync(
			Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(async () => await first.DisposeAsync().ConfigureAwait(false), cancellationToken))),
			Bound(harness),
			"disposing a lease from sixteen threads",
			cancellationToken).ConfigureAwait(false);

		DeviceLease third = await GrantAsync(harness, Request(key, capacity: 2), "a request after the first lease was released (one slot came back)", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable thirdDisposal = third.ConfigureAwait(false);
		_ = await BusyAsync(harness, Request(key, capacity: 2), "a request after one slot came back (the lease must not have released more than one)", cancellationToken).ConfigureAwait(false);
	}

	private static async Task NullRequestAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		_ = await ContractCheck.ThrowsWithinAsync<ArgumentNullException>(
			async () =>
			{
				DeviceLease granted = await harness.Coordinator.AcquireAsync(null!, cancellationToken).ConfigureAwait(false);
				await using ConfiguredAsyncDisposable grantedDisposal = granted.ConfigureAwait(false);
			},
			Bound(harness),
			"AcquireAsync(null)",
			cancellationToken).ConfigureAwait(false);
	}

	private static async Task InvalidRequestAsync(ILeaseCoordinatorContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("invalid");
		DeviceLeaseRequest[] invalid =
		[
			Request(key) with { Slots = 0 },
			Request(key, capacity: 0),
			Request(key) with { WaitTimeout = TimeSpan.FromSeconds(-2) },
			Request(key) with { Ttl = TimeSpan.Zero },
			Request(key) with { FailurePolicy = (DeviceLeaseFailurePolicy)7 },
			Request(" "),
		];

		foreach (DeviceLeaseRequest request in invalid)
		{
			ContractCheck.True(request.Validate().Count > 0, "The request of the scenario is valid, so it proves nothing.");
			_ = await ContractCheck.ThrowsWithinAsync<ArgumentException>(
				async () =>
				{
					DeviceLease granted = await harness.Coordinator.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
					await using ConfiguredAsyncDisposable grantedDisposal = granted.ConfigureAwait(false);
				},
				Bound(harness),
				"AcquireAsync(a request that is not valid)",
				cancellationToken).ConfigureAwait(false);
		}

		DeviceLease valid = await GrantAsync(harness, Request(key), "a valid request after the ones that are not valid (none of them may hold the slot)", cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable validDisposal = valid.ConfigureAwait(false);
	}
}
