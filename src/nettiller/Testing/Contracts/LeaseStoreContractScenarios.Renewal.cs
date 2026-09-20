// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <content>The scenarios about renewing a grant and releasing it.</content>
public static partial class LeaseStoreContractScenarios
{
	private static async Task RenewExtendsAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		RequireClock(harness);
		string key = NewKey("renew");
		TimeSpan ttl = ShortTtl(harness);

		DeviceLeaseGrant grant = await GrantedAsync(harness, ShortClaim(harness, key), "the claim for the only slot", cancellationToken).ConfigureAwait(false);

		await ElapseAsync(harness, ttl * 0.6, cancellationToken).ConfigureAwait(false);
		ContractCheck.True(await RenewedAsync(harness, grant, "the renewal within the time-to-live", cancellationToken).ConfigureAwait(false), "The renewal of a grant within its time-to-live answered false.");

		// Now past the first time-to-live, but within the extended one: the grant must be alive.
		await ElapseAsync(harness, ttl * 0.6, cancellationToken).ConfigureAwait(false);
		ContractCheck.True(await RenewedAsync(harness, grant, "the second renewal, after the first time-to-live would have run out", cancellationToken).ConfigureAwait(false), "The second renewal answered false, so the first renewal did not extend the grant from the time it was made.");
		_ = await BusyAsync(harness, ShortClaim(harness, key), "a claim while the renewed grant is held", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, grant, "the release of the grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task RenewAfterLapseAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		RequireClock(harness);
		string key = NewKey("late");
		TimeSpan ttl = ShortTtl(harness);

		DeviceLeaseGrant grant = await GrantedAsync(harness, ShortClaim(harness, key), "the claim for the only slot", cancellationToken).ConfigureAwait(false);

		await ElapseAsync(harness, ttl * 1.5, cancellationToken).ConfigureAwait(false);

		ContractCheck.False(await RenewedAsync(harness, grant, "the renewal after the time-to-live ran out", cancellationToken).ConfigureAwait(false), "The renewal of a grant that lapsed answered true, although nobody renewed it in time.");
		DeviceLeaseGrant next = await GrantedAsync(harness, ShortClaim(harness, key), "a claim after the lapsed grant was refused its renewal (the slot must be free)", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, next, "the release of the next grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task RenewAfterTakenAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		RequireClock(harness);
		string key = NewKey("taken");
		TimeSpan ttl = ShortTtl(harness);

		DeviceLeaseGrant lapsed = await GrantedAsync(harness, ShortClaim(harness, key), "the claim for the only slot", cancellationToken).ConfigureAwait(false);
		await ElapseAsync(harness, ttl * 1.5, cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant successor = await GrantedAsync(harness, ShortClaim(harness, key), "the claim that takes the slot after the lapse", cancellationToken).ConfigureAwait(false);

		ContractCheck.False(await RenewedAsync(harness, lapsed, "the renewal of the lapsed grant after another holder took the slot", cancellationToken).ConfigureAwait(false), "The renewal of a grant whose slot another holder took answered true.");

		_ = await BusyAsync(harness, ShortClaim(harness, key), "a claim after the refused renewal (the new holder must still hold the slot)", cancellationToken).ConfigureAwait(false);
		ContractCheck.True(await RenewedAsync(harness, successor, "the renewal of the new holder", cancellationToken).ConfigureAwait(false), "The renewal of the grant that took the slot answered false.");
		await ReleasedAsync(harness, successor, "the release of the new holder", cancellationToken).ConfigureAwait(false);
	}

	private static async Task RenewReleasedAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("released");

		DeviceLeaseGrant grant = await GrantedAsync(harness, Claim(key), "the claim for the only slot", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, grant, "the release of the grant", cancellationToken).ConfigureAwait(false);

		ContractCheck.False(await RenewedAsync(harness, grant, "the renewal of a released grant", cancellationToken).ConfigureAwait(false), "The renewal of a grant that was released answered true.");
		DeviceLeaseGrant again = await GrantedAsync(harness, Claim(key), "a claim after the renewal of the released grant (the renewal must not take the slot back)", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, again, "the release of the next grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task RenewNullAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		_ = await ContractCheck.ThrowsWithinAsync<ArgumentNullException>(
			async () => _ = await harness.Store.RenewAsync(null!, cancellationToken).ConfigureAwait(false),
			Bound(harness),
			"RenewAsync(null)",
			cancellationToken).ConfigureAwait(false);
	}

	private static async Task ReleaseFreesAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("free-slot");

		DeviceLeaseGrant holder = await GrantedAsync(harness, Claim(key), "the claim for the only slot", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Claim(key), "a claim while the slot is held", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, holder, "the release of the holder", cancellationToken).ConfigureAwait(false);

		DeviceLeaseGrant next = await GrantedAsync(harness, Claim(key), "a claim after the release", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, next, "the release of the next grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task ReleaseTwiceAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		string key = NewKey("twice");

		DeviceLeaseGrant first = await GrantedAsync(harness, Claim(key, capacity: 2), "the first claim for one of two slots", cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant second = await GrantedAsync(harness, Claim(key, capacity: 2), "the second claim for one of two slots", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, first, "the release of the first grant", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, first, "the second release of the first grant", cancellationToken).ConfigureAwait(false);

		DeviceLeaseGrant third = await GrantedAsync(harness, Claim(key, capacity: 2), "a claim after the first grant was released twice (one slot came back)", cancellationToken).ConfigureAwait(false);
		_ = await BusyAsync(harness, Claim(key, capacity: 2), "a claim after one slot came back (the second release must not have freed more than one)", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, second, "the release of the second grant", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, third, "the release of the third grant", cancellationToken).ConfigureAwait(false);
	}

	private static async Task ReleaseLapsedAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		RequireClock(harness);
		string key = NewKey("successor");
		TimeSpan ttl = ShortTtl(harness);

		DeviceLeaseGrant lapsed = await GrantedAsync(harness, ShortClaim(harness, key), "the claim for the only slot", cancellationToken).ConfigureAwait(false);
		await ElapseAsync(harness, ttl * 1.5, cancellationToken).ConfigureAwait(false);
		DeviceLeaseGrant successor = await GrantedAsync(harness, ShortClaim(harness, key), "the claim that takes the slot after the lapse", cancellationToken).ConfigureAwait(false);

		await ReleasedAsync(harness, lapsed, "the release of the lapsed grant", cancellationToken).ConfigureAwait(false);

		_ = await BusyAsync(harness, ShortClaim(harness, key), "a claim after the lapsed grant was released (the release must not free the slot of the new holder)", cancellationToken).ConfigureAwait(false);
		await ReleasedAsync(harness, successor, "the release of the new holder", cancellationToken).ConfigureAwait(false);
	}

	private static async Task ReleaseNullAsync(ILeaseStoreContractHarness harness, CancellationToken cancellationToken)
	{
		_ = await ContractCheck.ThrowsWithinAsync<ArgumentNullException>(
			async () => await harness.Store.ReleaseAsync(null!, cancellationToken).ConfigureAwait(false),
			Bound(harness),
			"ReleaseAsync(null)",
			cancellationToken).ConfigureAwait(false);
	}
}
