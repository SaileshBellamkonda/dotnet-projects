// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="LeaseCoordinatorContractScenarios"/>: derive a test class in the test project of an <see cref="IDeviceLeaseCoordinator"/> implementation, supply its harness, and every scenario of the lease
/// coordinator contract runs against that coordinator as a test of the same name.
/// </summary>
/// <remarks>
/// A scenario that does not apply to the coordinator (the harness says it honours the time-to-live, acts on the failure policy or can lose a lease, or it supplies no clock the scenarios can advance) is reported as skipped with the
/// reason.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class LeaseCoordinatorContractTests
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<ILeaseCoordinatorContractHarness> CreateHarnessAsync();

	/// <summary>A request for a free device is granted at once, with a lease for the key of the request and the one slot it asked for.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_OnAFreeDevice_GrantsALeaseForTheKey() => RunAsync(nameof(Acquire_OnAFreeDevice_GrantsALeaseForTheKey));

	/// <summary>A request for a device whose only slot is held waits, and is granted when the slot is released.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WhenTheSlotIsHeld_WaitsUntilItIsReleased() => RunAsync(nameof(Acquire_WhenTheSlotIsHeld_WaitsUntilItIsReleased));

	/// <summary>The capacity of the request is the number of simultaneous holders: the second is granted, the third is refused until a slot is released.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithCapacityTwo_AllowsTwoHoldersAndBlocksTheThird() => RunAsync(nameof(Acquire_WithCapacityTwo_AllowsTwoHoldersAndBlocksTheThird));

	/// <summary>Devices with different keys do not limit each other.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_ForDifferentKeys_DoesNotBlock() => RunAsync(nameof(Acquire_ForDifferentKeys_DoesNotBlock));

	/// <summary>Keys are compared ignoring case, so one device cannot be reached twice by spelling its key differently.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_ForTheSameKeyInDifferentCase_SharesOneSlot() => RunAsync(nameof(Acquire_ForTheSameKeyInDifferentCase_SharesOneSlot));

	/// <summary>While a slot of a key is held, the capacity of the first request stays: a later request with a larger capacity gets no more slots.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WhileTheKeyIsHeld_KeepsTheCapacityOfTheFirstRequest() => RunAsync(nameof(Acquire_WhileTheKeyIsHeld_KeepsTheCapacityOfTheFirstRequest));

	/// <summary>When no slot of a key is held any more, the capacity of the next request is the one that counts.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_AfterEveryLeaseIsReleased_UsesTheNewCallersCapacity() => RunAsync(nameof(Acquire_AfterEveryLeaseIsReleased_UsesTheNewCallersCapacity));

	/// <summary>A wait is bounded by the wait limit of the request and ends with a DeviceBusyException, not before the limit and not with another exception.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WhenNoSlotFreesUpInTime_ThrowsDeviceBusyException() => RunAsync(nameof(Acquire_WhenNoSlotFreesUpInTime_ThrowsDeviceBusyException));

	/// <summary>A request with a wait limit of zero does not wait: when the slot is taken it ends at once with a DeviceBusyException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithZeroTimeoutAndATakenSlot_ThrowsDeviceBusyException() => RunAsync(nameof(Acquire_WithZeroTimeoutAndATakenSlot_ThrowsDeviceBusyException));

	/// <summary>A request with an infinite wait limit waits however much time passes, until a slot is released.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithInfiniteTimeout_WaitsUntilTheSlotIsReleased() => RunAsync(nameof(Acquire_WithInfiniteTimeout_WaitsUntilTheSlotIsReleased));

	/// <summary>A caller that cancels a wait gets an OperationCanceledException, not a DeviceBusyException, and the cancelled request holds nothing.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WhenTheCallerCancels_ThrowsOperationCanceledAndHoldsNothing() => RunAsync(nameof(Acquire_WhenTheCallerCancels_ThrowsOperationCanceledAndHoldsNothing));

	/// <summary>A token that is cancelled before the call is a cancellation, even when a slot is free, and takes no slot.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithACancelledToken_ThrowsWithoutTakingASlot() => RunAsync(nameof(Acquire_WithACancelledToken_ThrowsWithoutTakingASlot));

	/// <summary>A request for two slots takes both together and holds both until the lease is disposed.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithTwoSlots_HoldsBothUntilTheLeaseIsDisposed() => RunAsync(nameof(Acquire_WithTwoSlots_HoldsBothUntilTheLeaseIsDisposed));

	/// <summary>A request for two slots of three leaves the third for another caller.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithTwoSlotsOnACapacityOfThree_LeavesOneSlotFree() => RunAsync(nameof(Acquire_WithTwoSlotsOnACapacityOfThree_LeavesOneSlotFree));

	/// <summary>A request for more slots than the capacity gets the capacity at once and never waits for slots that cannot exist; the lease says how many it holds.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithTwoSlotsOnACapacityOfOne_GrantsTheOneSlotWithoutWaiting() => RunAsync(nameof(Acquire_WithTwoSlotsOnACapacityOfOne_GrantsTheOneSlotWithoutWaiting));

	/// <summary>Two requests for two slots of two never each hold one slot and wait for the other's: one of them gets both, the other waits for the whole pair.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithTwoSlotsCalledTwice_NeverLetsEachHoldOneSlotAndWaitForTheOther() => RunAsync(nameof(Acquire_WithTwoSlotsCalledTwice_NeverLetsEachHoldOneSlotAndWaitForTheOther));

	/// <summary>A request for two slots that cannot get both in time ends with a DeviceBusyException and gives back what it had taken.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithTwoSlotsWhenTheSecondSlotDoesNotFreeUpInTime_ThrowsBusyAndHoldsNothing() => RunAsync(nameof(Acquire_WithTwoSlotsWhenTheSecondSlotDoesNotFreeUpInTime_ThrowsBusyAndHoldsNothing));

	/// <summary>A request for two slots that is cancelled while it waits for the second slot ends with an OperationCanceledException and gives back what it had taken.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithTwoSlotsWhenTheCallerCancelsWhileWaiting_ThrowsCancelledAndHoldsNothing() => RunAsync(nameof(Acquire_WithTwoSlotsWhenTheCallerCancelsWhileWaiting_ThrowsCancelledAndHoldsNothing));

	/// <summary>The fencing token of a grant is greater than the token of every earlier grant for the same key, also after the key was released.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_EveryGrantOfAKey_GetsAGreaterFenceTokenThanTheOneBefore() => RunAsync(nameof(Acquire_EveryGrantOfAKey_GetsAGreaterFenceTokenThanTheOneBefore));

	/// <summary>Grants for one key that are made at the same time get different fencing tokens.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_ConcurrentGrantsOfAKey_GetUniqueFenceTokens() => RunAsync(nameof(Acquire_ConcurrentGrantsOfAKey_GetUniqueFenceTokens));

	/// <summary>A request with a time-to-live and a failure policy of its own is valid and is granted and released like any other.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithATtlAndAFailurePolicy_IsGrantedLikeAnyOtherRequest() => RunAsync(nameof(Acquire_WithATtlAndAFailurePolicy_IsGrantedLikeAnyOtherRequest));

	/// <summary>A coordinator that does not honour the time-to-live keeps a lease until it is disposed, however short the time-to-live is.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Lease_WhenTheCoordinatorIgnoresTheTtl_StaysHeldAfterTheTtl() => RunAsync(nameof(Lease_WhenTheCoordinatorIgnoresTheTtl_StaysHeldAfterTheTtl));

	/// <summary>A coordinator that does not act on the failure policy grants and refuses alike under both policies.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WhenTheCoordinatorIgnoresTheFailurePolicy_RefusesAlikeUnderBothPolicies() => RunAsync(nameof(Acquire_WhenTheCoordinatorIgnoresTheFailurePolicy_RefusesAlikeUnderBothPolicies));

	/// <summary>A coordinator that cannot lose a lease never cancels its lost token, while the lease is held and after it is released.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Lease_WhenTheCoordinatorCannotLoseLeases_NeverCancelsTheLostToken() => RunAsync(nameof(Lease_WhenTheCoordinatorCannotLoseLeases_NeverCancelsTheLostToken));

	/// <summary>Disposing a lease again changes nothing: the slot it released is not released twice, so the next holder keeps its slot.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Lease_DisposedTwice_ReleasesOnlyOnce() => RunAsync(nameof(Lease_DisposedTwice_ReleasesOnlyOnce));

	/// <summary>A lease that is disposed from many threads at once releases its slots once.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Lease_DisposedConcurrently_ReleasesOnlyOnce() => RunAsync(nameof(Lease_DisposedConcurrently_ReleasesOnlyOnce));

	/// <summary>A waiter whose wait limit ran out neither takes nor frees the slot of the holder, which stays held until the holder disposes its lease.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WhenAWaiterTimesOut_LeavesTheHoldersSlotHeld() => RunAsync(nameof(Acquire_WhenAWaiterTimesOut_LeavesTheHoldersSlotHeld));

	/// <summary>A null request is a programming error and fails with ArgumentNullException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithANullRequest_ThrowsArgumentNull() => RunAsync(nameof(Acquire_WithANullRequest_ThrowsArgumentNull));

	/// <summary>A request that DeviceLeaseRequest.Validate reports as not valid fails with ArgumentException before anything is taken.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Acquire_WithAnInvalidRequest_ThrowsArgumentExceptionAndTakesNothing() => RunAsync(nameof(Acquire_WithAnInvalidRequest_ThrowsArgumentExceptionAndTakesNothing));

	private async Task RunAsync(string name)
	{
		ContractScenario<ILeaseCoordinatorContractHarness> scenario = LeaseCoordinatorContractScenarios.Find(name);
		await using ILeaseCoordinatorContractHarness harness = await CreateHarnessAsync();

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
