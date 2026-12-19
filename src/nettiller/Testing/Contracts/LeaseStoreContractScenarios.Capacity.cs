// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <content>The scenarios about the capacity of a key and about claims for several slots.</content>
public static partial class LeaseStoreContractScenarios
{
	private static async Task FreeKeyAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("free");

		DeviceLeaseGrant grant = await GrantedAsync(harness, Claim(key), "a claim for a free key", cancellationToken).ConfigureAwait(false);

		ContractCheck.Equal(1, grant.Slots, "the slots of the grant for a claim for one slot");
		await ReleasedAsync(harness, grant, "the release of the grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task NoRoomAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("full");

		DeviceLeaseGrant holder = await GrantedAsync(harness, Claim(key), "the claim for the only slot", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Claim(key), "a claim for the slot that is held", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Claim(key), "a second claim for the slot that is held (the first must not have taken anything)", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, holder, "the release of the holder", cancellationToken).ConfigureAwait(false);

		DeviceLeaseGrant again = await GrantedAsync(harness, Claim(key), "a claim after the holder released the slot (the refused claims must hold nothing)", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, again, "the release of the last grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task CapacityTwoAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("two");

		DeviceLeaseGrant first = await GrantedAsync(harness, Claim(key, capacity: 2), "the first claim for two slots", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant second = await GrantedAsync(harness, Claim(key, capacity: 2), "the second claim for two slots", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Claim(key, capacity: 2), "the third claim for two slots", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, first, "the release of the first grant", cancellationToken).ConfigureAwait(false);

		DeviceLeaseGrant third = await GrantedAsync(harness, Claim(key, capacity: 2), "a claim after one of two slots was released", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, second, "the release of the second grant", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, third, "the release of the third grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task MoreSlotsThanCapacityAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("one");

		DeviceLeaseGrant grant = await GrantedAsync(harness, Claim(key, capacity: 1, slots: 2), "the claim for two slots of a device that has one", cancellationToken).ConfigureAwait(false);

		ContractCheck.Equal(1, grant.Slots, "the slots of the grant for a claim for more slots than the capacity");
		_ = await BusyAsync(harness, Claim(key, capacity: 1), "a claim while the one slot is held", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, grant, "the release of the grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task BothOrNoneAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("pair");

		DeviceLeaseGrant plain = await GrantedAsync(harness, Claim(key, capacity: 3), "the claim for one of three slots", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Claim(key, capacity: 3, slots: 3), "the claim for three slots of which two are free", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant pair = await GrantedAsync(harness, Claim(key, capacity: 3, slots: 2), "the claim for the two slots that are free (the refused claim must have taken none of them)", cancellationToken).ConfigureAwait(false);
		ContractCheck.Equal(2, pair.Slots, "the slots of the grant for the pair");
		_ = await BusyAsync(harness, Claim(key, capacity: 3), "a claim when all three slots are held", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, pair, "the release of the pair", cancellationToken).ConfigureAwait(false);

		DeviceLeaseGrant one = await GrantedAsync(harness, Claim(key, capacity: 3), "a claim after the pair was released", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant two = await GrantedAsync(harness, Claim(key, capacity: 3), "a second claim after the pair was released (the release must give back both slots)", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Claim(key, capacity: 3), "a claim when all three slots are held again", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, plain, "the release of the first grant", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, one, "the release of the grant after the pair", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, two, "the release of the second grant after the pair", cancellationToken).ConfigureAwait(false);
	}

	private static async Task FirstCapacityAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("first");

		DeviceLeaseGrant first = await GrantedAsync(harness, Claim(key, capacity: 1), "the first claim, which fixes the capacity", cancellationToken).ConfigureAwait(false);

		_ = await BusyAsync(harness, Claim(key, capacity: 5), "a claim for a larger capacity while the key is held", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, first, "the release of the first grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task NewCapacityAfterReleaseAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("again");

		DeviceLeaseGrant first = await GrantedAsync(harness, Claim(key, capacity: 1), "the first claim, with a capacity of one", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, first, "the release of the first grant", cancellationToken).ConfigureAwait(false);

		DeviceLeaseGrant a = await GrantedAsync(harness, Claim(key, capacity: 3), "the first claim for three slots after the release", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant b = await GrantedAsync(harness, Claim(key, capacity: 3), "the second claim for three slots after the release", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant c = await GrantedAsync(harness, Claim(key, capacity: 3), "the third claim for three slots after the release", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Claim(key, capacity: 3), "the fourth claim for three slots", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, a, "the release of the first of three grants", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, b, "the release of the second of three grants", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, c, "the release of the third of three grants", cancellationToken).ConfigureAwait(false);
	}

	private static async Task DifferentKeysAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceLeaseGrant a = await GrantedAsync(harness, Claim(NewKey("sw01")), "the claim for the first device", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant b = await GrantedAsync(harness, Claim(NewKey("sw01-alt")), "the claim for a device on another port", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant c = await GrantedAsync(harness, Claim(NewKey("sw02")), "the claim for a second device", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant d = await GrantedAsync(harness, Claim(NewKey("cmdb")), "the claim for a device that has an identity of its own", cancellationToken).ConfigureAwait(false);

		foreach (DeviceLeaseGrant grant in (DeviceLeaseGrant[])[a, b, c, d])
		{
			await ReleasedAsync(harness, grant, "the release of a grant", cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task ProtocolQualifiedKeyAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string identity = NewKey("sw01");
		DeviceLeaseClaim qualified = Claim($"{identity}#HTTPS");
		DeviceLeaseGrant bare = await GrantedAsync(harness, Claim(identity), "the claim for the identity", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant protocol = await GrantedAsync(harness, qualified, "the claim for the identity and a protocol, while the identity is held", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, bare, "the release of the identity", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, qualified, "the second claim for the protocol, after only the identity was released", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, protocol, "the release of the protocol key", cancellationToken).ConfigureAwait(false);
	}

	private static async Task LongestKeyAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		DeviceLeaseClaim claim = Claim(NewKey("long").PadRight(MAX_KEY_LENGTH, 'K'));
		DeviceLeaseGrant grant = await GrantedAsync(harness, claim, "the claim for a key of 512 characters", cancellationToken).ConfigureAwait(false);

		_ = await BusyAsync(harness, claim, "the second claim for the key of 512 characters", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, grant, "the release of the key of 512 characters", cancellationToken).ConfigureAwait(false);
	}

	private static async Task SharedPrefixAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string prefix = NewKey("prefix").PadRight(MAX_KEY_LENGTH - 1, 'K');
		DeviceLeaseGrant first = await GrantedAsync(harness, Claim($"{prefix}A"), "the claim for the first of two long keys", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant second = await GrantedAsync(harness, Claim($"{prefix}B"), "the claim for a key that differs from a held one in its last character", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, first, "the release of a grant", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, second, "the release of a grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task ConcurrentCapacityAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		await ClaimTogetherAsync(harness, capacity: 1, cancellationToken).ConfigureAwait(false);
		await ClaimTogetherAsync(harness, capacity: 4, cancellationToken).ConfigureAwait(false);
	}

	// Many claims for one key at the same time: the room is decided atomically, so exactly as many are granted as the capacity allows and every other claim is busy and holds nothing.
	private static async Task ClaimTogetherAsync(ILeaseStoreContractHarness harness, int capacity, CancellationToken cancellationToken)
	{
		string key = NewKey("race");
		string subject = $"the {CONCURRENT_CALLERS} concurrent claims for a key with a capacity of {capacity}";
		DeviceLeaseAcquisition[] answers = await ContractCheck.CompletesWithinAsync(
			Task.WhenAll(Enumerable.Range(0, CONCURRENT_CALLERS).Select(_ => Task.Run(() => StartAsk(harness, Claim(key, capacity: capacity), cancellationToken), cancellationToken))),
			Bound(harness),
			subject,
			cancellationToken).ConfigureAwait(false);

		List<DeviceLeaseGrant> grants = [.. answers.Where(static answer => answer.Grant is not null).Select(static answer => answer.Grant!)];
		try
		{
			int granted = answers.Count(static answer => answer.Status == DeviceLeaseAcquisitionStatus.Granted);
			ContractCheck.Equal(capacity, granted, $"the number of claims granted among {subject}");
			ContractCheck.Equal(capacity, grants.Count, $"the number of grants among {subject}");
			ContractCheck.Equal(CONCURRENT_CALLERS - capacity, answers.Count(static answer => answer.Status == DeviceLeaseAcquisitionStatus.Busy && answer.Grant is null), $"the number of busy answers without a grant among {subject}");
		}
		finally
		{
			foreach (DeviceLeaseGrant grant in grants)
			{
				await harness.Store.ReleaseAsync(grant, CancellationToken.None).ConfigureAwait(false);
			}
		}

		DeviceLeaseGrant again = await GrantedAsync(harness, Claim(key, capacity: capacity), "a claim after the concurrent grants were released (the busy claims must have held nothing)", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, again, "the release of the grant after the concurrent claims", cancellationToken).ConfigureAwait(false);
	}
}
