// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <content>The scenarios about the fencing token of a grant, about expiry, and about the arguments of a claim.</content>
public static partial class LeaseStoreContractScenarios
{
	private static async Task FenceIncreasesAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string first = NewKey("fence-a");
		string second = NewKey("fence-b");
		List<long> tokensOfFirst = [];
		List<long> tokensOfSecond = [];

		for (int round = 0; round < 5; round++)
		{
			DeviceLeaseGrant a = await GrantedAsync(harness, Claim(first), "a claim for the first device", cancellationToken).ConfigureAwait(false);
			tokensOfFirst.Add(a.FenceToken);
			DeviceLeaseGrant b = await GrantedAsync(harness, Claim(second), "a claim for the second device", cancellationToken).ConfigureAwait(false);
			tokensOfSecond.Add(b.FenceToken);
			await ReleasedAsync(harness, a, "the release of the grant for the first device", cancellationToken).ConfigureAwait(false);
			await ReleasedAsync(harness, b, "the release of the grant for the second device", cancellationToken).ConfigureAwait(false);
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

	private static async Task FenceUniqueAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("fence-c");
		DeviceLeaseAcquisition[] answers = await ContractCheck.CompletesWithinAsync(
			Task.WhenAll(Enumerable.Range(0, CONCURRENT_CALLERS).Select(_ => Task.Run(() => StartAsk(harness, Claim(key, capacity: CONCURRENT_CALLERS), cancellationToken), cancellationToken))),
			Bound(harness),
			"the concurrent claims for one key",
			cancellationToken).ConfigureAwait(false);

		List<DeviceLeaseGrant> grants = [.. answers.Where(static answer => answer.Grant is not null).Select(static answer => answer.Grant!)];
		try
		{
			ContractCheck.Equal(CONCURRENT_CALLERS, grants.Count, $"the number of grants among {CONCURRENT_CALLERS} concurrent claims for a capacity of {CONCURRENT_CALLERS}");
			ContractCheck.Equal(CONCURRENT_CALLERS, grants.Select(static grant => grant.FenceToken).Distinct().Count(), "the number of different fencing tokens among the concurrent grants");
		}
		finally
		{
			foreach (DeviceLeaseGrant grant in grants)
			{
				await harness.Store.ReleaseAsync(grant, CancellationToken.None).ConfigureAwait(false);
			}
		}
	}

	private static async Task TtlRanOutAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		RequireClock(harness);
		string key = NewKey("lapse");
		TimeSpan ttl = ShortTtl(harness);

		DeviceLeaseGrant lapsed = await GrantedAsync(harness, ShortClaim(harness, key), "the claim for the only slot", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, ShortClaim(harness, key), "a claim while the grant is within its time-to-live", cancellationToken).ConfigureAwait(false);

		await ElapseAsync(harness, ttl * 1.5, cancellationToken).ConfigureAwait(false);

		DeviceLeaseGrant next = await GrantedAsync(harness, ShortClaim(harness, key), "a claim after the time-to-live of the holder ran out without a renewal", cancellationToken).ConfigureAwait(false);
		ContractCheck.True(next.FenceToken > lapsed.FenceToken, $"The grant after the lapse got the fencing token {next.FenceToken}, which is not greater than the token {lapsed.FenceToken} of the grant that lapsed.");
		_ = await BusyAsync(harness, ShortClaim(harness, key), "a claim while the grant after the lapse is held", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, next, "the release of the grant after the lapse", cancellationToken).ConfigureAwait(false);
	}

	private static async Task CancelledTokenAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("precancelled");
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync().ConfigureAwait(false);

		_ = await ContractCheck.ThrowsWithinAsync<OperationCanceledException>(
			async () => _ = await harness.Store.TryAcquireAsync(Claim(key), cancellation.Token).ConfigureAwait(false),
			Bound(harness),
			"TryAcquireAsync with a token that was cancelled before the call",
			cancellationToken).ConfigureAwait(false);

		DeviceLeaseGrant again = await GrantedAsync(harness, Claim(key), "a claim after the one with the cancelled token (that call must not hold the slot)", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, again, "the release of the grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task NullClaimAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		_ = await ContractCheck.ThrowsWithinAsync<ArgumentNullException>(
			async () => _ = await harness.Store.TryAcquireAsync(null!, cancellationToken).ConfigureAwait(false),
			Bound(harness),
			"TryAcquireAsync(null)",
			cancellationToken).ConfigureAwait(false);
	}

	private static async Task InvalidClaimAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("invalid");
		DeviceLeaseClaim[] invalid =
		[
			Claim(key) with { Slots = 0 },
			Claim(key, capacity: 0),
			Claim(key) with { Ttl = TimeSpan.Zero },
			Claim(key) with { Ttl = TimeSpan.FromSeconds(-1) },
			Claim(" "),
		];

		foreach (DeviceLeaseClaim claim in invalid)
		{
			ContractCheck.True(claim.Validate().Count > 0, "The claim of the scenario is valid, so it proves nothing.");
			_ = await ContractCheck.ThrowsWithinAsync<ArgumentException>(
				async () => _ = await harness.Store.TryAcquireAsync(claim, cancellationToken).ConfigureAwait(false),
				Bound(harness),
				"TryAcquireAsync(a claim that is not valid)",
				cancellationToken).ConfigureAwait(false);
		}

		DeviceLeaseGrant valid = await GrantedAsync(harness, Claim(key), "a valid claim after the ones that are not valid (none of them may hold the slot)", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, valid, "the release of the grant", cancellationToken).ConfigureAwait(false);
	}
}
