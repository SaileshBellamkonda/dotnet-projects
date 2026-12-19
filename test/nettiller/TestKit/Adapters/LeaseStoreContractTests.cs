// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="LeaseStoreContractScenarios"/>: derive a test class in the test project of an <see cref="IDeviceLeaseStore"/> implementation, supply its harness, and every scenario of the lease store
/// contract runs against that store as a test of the same name.
/// </summary>
/// <remarks>
/// A scenario that does not apply to the store (it expires its grants on a clock the scenarios cannot advance, and the harness supplies no <see cref="ManualTimeProvider"/>) is reported as skipped with the reason.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class LeaseStoreContractTests
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<ILeaseStoreContractHarness> CreateHarnessAsync();

	/// <summary>A claim for a free key is granted at once, with a grant for the key of the claim, the one slot it asked for, and a time-to-live that is positive and not longer than the one claimed.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_OnAFreeKey_GrantsTheClaimedSlotsAndTtl() => RunAsync(nameof(TryAcquire_OnAFreeKey_GrantsTheClaimedSlotsAndTtl));

	/// <summary>A claim that does not fit is answered busy at once, without a grant and with a hint that is not negative, and it takes nothing.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WhenNoRoom_ReturnsBusyWithoutWaiting() => RunAsync(nameof(TryAcquire_WhenNoRoom_ReturnsBusyWithoutWaiting));

	/// <summary>The capacity of the claim is the number of simultaneous holders: the second claim is granted, the third is busy until a grant is released.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WithCapacityTwo_GrantsTwoAndRefusesTheThird() => RunAsync(nameof(TryAcquire_WithCapacityTwo_GrantsTwoAndRefusesTheThird));

	/// <summary>A claim for more slots than the capacity gets the capacity at once and never waits for slots that cannot exist; the grant says how many it holds.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WithMoreSlotsThanCapacity_GrantsTheCapacity() => RunAsync(nameof(TryAcquire_WithMoreSlotsThanCapacity_GrantsTheCapacity));

	/// <summary>A claim for two slots takes both together; when only one is free it is answered busy and takes neither.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WithTwoSlots_TakesBothOrNone() => RunAsync(nameof(TryAcquire_WithTwoSlots_TakesBothOrNone));

	/// <summary>While a grant of a key is held, the capacity of the claim that was granted first stays: a later claim with a larger capacity gets no more slots.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WhileHeld_KeepsTheCapacityOfTheFirstClaim() => RunAsync(nameof(TryAcquire_WhileHeld_KeepsTheCapacityOfTheFirstClaim));

	/// <summary>When no grant of a key is held any more, the capacity of the next claim is the one that counts.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_AfterEveryGrantWasReleased_UsesTheNewCapacity() => RunAsync(nameof(TryAcquire_AfterEveryGrantWasReleased_UsesTheNewCapacity));

	/// <summary>Devices with different keys do not limit each other.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_ForDifferentKeys_DoesNotInterfere() => RunAsync(nameof(TryAcquire_ForDifferentKeys_DoesNotInterfere));

	/// <summary>A key that adds a protocol to the identity of a device is limited apart from the identity alone.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WithAProtocolQualifiedKey_IsIndependentOfTheBareIdentity() => RunAsync(nameof(TryAcquire_WithAProtocolQualifiedKey_IsIndependentOfTheBareIdentity));

	/// <summary>A key of 512 characters is taken and limited like any other.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WithA512CharacterKey_IsAccepted() => RunAsync(nameof(TryAcquire_WithA512CharacterKey_IsAccepted));

	/// <summary>Keys that differ only in their last character are different keys.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WithTwoKeysSharingAPrefix_DoNotInterfere() => RunAsync(nameof(TryAcquire_WithTwoKeysSharingAPrefix_DoNotInterfere));

	/// <summary>The fencing token of a grant is at least 1 (0 is the token of a lease that no store gave) and greater than the token of every earlier grant for the same key, also after the key was released.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_EveryGrantOfAKey_GetsAGreaterFenceThanTheOneBefore() => RunAsync(nameof(TryAcquire_EveryGrantOfAKey_GetsAGreaterFenceThanTheOneBefore));

	/// <summary>Grants that are made at the same time get different fencing tokens.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_ConcurrentGrants_GetUniqueFences() => RunAsync(nameof(TryAcquire_ConcurrentGrants_GetUniqueFences));

	/// <summary>Claims that are made at the same time for one key take no more slots than its capacity: with a capacity of one exactly one claim is granted, with a capacity of four exactly four, and every other claim is busy and holds nothing.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_ConcurrentClaims_NeverTakeMoreThanTheCapacity() => RunAsync(nameof(TryAcquire_ConcurrentClaims_NeverTakeMoreThanTheCapacity));

	/// <summary>A grant that is not renewed lapses when its time-to-live runs out on the clock of the store: the next claim is granted, with a fencing token greater than the lapsed grant's.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_AfterTheTtlRanOut_ReclaimsTheSlotsWithAGreaterFence() => RunAsync(nameof(TryAcquire_AfterTheTtlRanOut_ReclaimsTheSlotsWithAGreaterFence));

	/// <summary>A token that is cancelled before the call is a cancellation, even when there is room, and the call takes nothing.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WithACancelledToken_ThrowsAndTakesNothing() => RunAsync(nameof(TryAcquire_WithACancelledToken_ThrowsAndTakesNothing));

	/// <summary>A null claim is a programming error and fails with ArgumentNullException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WithANullClaim_ThrowsArgumentNull() => RunAsync(nameof(TryAcquire_WithANullClaim_ThrowsArgumentNull));

	/// <summary>A claim that DeviceLeaseClaim.Validate reports as not valid fails with ArgumentException before anything is taken.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryAcquire_WithAnInvalidClaim_ThrowsArgumentExceptionAndTakesNothing() => RunAsync(nameof(TryAcquire_WithAnInvalidClaim_ThrowsArgumentExceptionAndTakesNothing));

	/// <summary>A renewal of a live grant answers true and extends the grant from the time of the renewal, so the grant outlives its first time-to-live.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Renew_BeforeTheTtlRunsOut_ReturnsTrueAndExtendsFromNow() => RunAsync(nameof(Renew_BeforeTheTtlRunsOut_ReturnsTrueAndExtendsFromNow));

	/// <summary>A renewal of a grant that lapsed answers false, although no other holder took its slots; the slots are free again.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Renew_AfterTheTtlRanOut_ReturnsFalseEvenIfNobodyElseHoldsTheSlots() => RunAsync(nameof(Renew_AfterTheTtlRanOut_ReturnsFalseEvenIfNobodyElseHoldsTheSlots));

	/// <summary>A renewal of a grant whose slots another holder took after it lapsed answers false and does not disturb the new holder.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Renew_AfterAnotherHolderTookTheSlots_ReturnsFalse() => RunAsync(nameof(Renew_AfterAnotherHolderTookTheSlots_ReturnsFalse));

	/// <summary>A renewal of a grant that was released answers false.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Renew_ForAReleasedGrant_ReturnsFalse() => RunAsync(nameof(Renew_ForAReleasedGrant_ReturnsFalse));

	/// <summary>A null grant is a programming error and fails with ArgumentNullException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Renew_WithANullGrant_ThrowsArgumentNull() => RunAsync(nameof(Renew_WithANullGrant_ThrowsArgumentNull));

	/// <summary>A release gives the slots of the grant back, so the next claim is granted.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Release_FreesTheSlots() => RunAsync(nameof(Release_FreesTheSlots));

	/// <summary>Releasing a grant again changes nothing: the slots it released are not released twice, so the next holder keeps its slot.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Release_Twice_FreesOnce() => RunAsync(nameof(Release_Twice_FreesOnce));

	/// <summary>Releasing a grant that lapsed frees nothing of the holder that took its slots after it.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Release_OfALapsedGrant_DoesNotFreeASuccessorsSlots() => RunAsync(nameof(Release_OfALapsedGrant_DoesNotFreeASuccessorsSlots));

	/// <summary>A null grant is a programming error and fails with ArgumentNullException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Release_WithANullGrant_ThrowsArgumentNull() => RunAsync(nameof(Release_WithANullGrant_ThrowsArgumentNull));

	private async Task RunAsync(string name)
	{
		ContractScenario<ILeaseStoreContractHarness> scenario = LeaseStoreContractScenarios.Find(name);
		await using ILeaseStoreContractHarness harness = await CreateHarnessAsync();

		try
		{
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
