// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IDeviceLeaseCoordinator"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the coordinator side of the lease seam as <see cref="IDeviceLeaseCoordinator"/> documents it: the first request for a key fixes the capacity while the key is held; keys are compared ignoring case; the slots of one
/// request are granted together or not at all, and a request that needs more slots than the capacity gets the capacity; a wait is bounded by <see cref="DeviceLeaseRequest.WaitTimeout"/> and ends with a
/// <see cref="DeviceBusyException"/>; a cancelled or timed-out wait holds nothing; the fencing token of a grant is greater than the one of every earlier grant for the same key; a lease is released once, however often and from
/// however many threads it is disposed; and a request that is null or not valid is refused before anything is taken. The scenarios that depend on what the coordinator says about itself (the time-to-live, the failure policy,
/// the loss of a lease) run only for a harness whose <see cref="LeaseCoordinatorContractCapabilities"/> say so, and are reported as not applicable otherwise.
/// </para>
/// <para>
/// The scenarios do not check what is particular to one implementation: the text of a busy message, how many devices a coordinator tracks, the order of fencing tokens across different keys, or whether a key is trimmed.
/// A call is always bounded, so a coordinator that hangs fails the scenario with a message instead of hanging the run.
/// The set uses no reflection and no test framework; an adapter of the test framework in use runs each scenario as a test of the same name.
/// </para>
/// </remarks>
public static partial class LeaseCoordinatorContractScenarios
{
	private const int CONCURRENT_CALLERS = 32;

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _sharedBound = TimeSpan.FromMinutes(2);

	private static readonly TimeSpan _fakeLimit = TimeSpan.FromSeconds(5);

	private static readonly TimeSpan _realLimit = TimeSpan.FromMilliseconds(400);

	private static readonly TimeSpan _realSettle = TimeSpan.FromMilliseconds(100);

	/// <summary>Lists the scenarios of the lease coordinator contract.</summary>
	/// <value>The scenarios, in the order of the contract: capacity, waiting and cancellation, several slots, fencing and the optional behaviours, release, arguments.</value>
	public static IReadOnlyList<ContractScenario<ILeaseCoordinatorContractHarness>> All { get; } =
	[
		new("Acquire_OnAFreeDevice_GrantsALeaseForTheKey", "A request for a free device is granted at once, with a lease for the key of the request and the one slot it asked for.", FreeDeviceAsync),
		new("Acquire_WhenTheSlotIsHeld_WaitsUntilItIsReleased", "A request for a device whose only slot is held waits, and is granted when the slot is released.", WaitsForReleaseAsync),
		new("Acquire_WithCapacityTwo_AllowsTwoHoldersAndBlocksTheThird", "The capacity of the request is the number of simultaneous holders: the second is granted, the third is refused until a slot is released.", CapacityTwoAsync),
		new("Acquire_ForDifferentKeys_DoesNotBlock", "Devices with different keys do not limit each other.", DifferentKeysAsync),
		new("Acquire_ForTheSameKeyInDifferentCase_SharesOneSlot", "Keys are compared ignoring case, so one device cannot be reached twice by spelling its key differently.", KeyCaseAsync),
		new("Acquire_WhileTheKeyIsHeld_KeepsTheCapacityOfTheFirstRequest", "While a slot of a key is held, the capacity of the first request stays: a later request with a larger capacity gets no more slots.", FirstCapacityAsync),
		new("Acquire_AfterEveryLeaseIsReleased_UsesTheNewCallersCapacity", "When no slot of a key is held any more, the capacity of the next request is the one that counts.", NewCapacityAfterReleaseAsync),
		new("Acquire_WhenNoSlotFreesUpInTime_ThrowsDeviceBusyException", "A wait is bounded by the wait limit of the request and ends with a DeviceBusyException, not before the limit and not with another exception.", TimeoutAsync),
		new("Acquire_WithZeroTimeoutAndATakenSlot_ThrowsDeviceBusyException", "A request with a wait limit of zero does not wait: when the slot is taken it ends at once with a DeviceBusyException.", ZeroTimeoutAsync),
		new("Acquire_WithInfiniteTimeout_WaitsUntilTheSlotIsReleased", "A request with an infinite wait limit waits however much time passes, until a slot is released.", InfiniteTimeoutAsync),
		new("Acquire_WhenTheCallerCancels_ThrowsOperationCanceledAndHoldsNothing", "A caller that cancels a wait gets an OperationCanceledException, not a DeviceBusyException, and the cancelled request holds nothing.", CancelWhileWaitingAsync),
		new("Acquire_WithACancelledToken_ThrowsWithoutTakingASlot", "A token that is cancelled before the call is a cancellation, even when a slot is free, and takes no slot.", CancelledTokenAsync),
		new("Acquire_WithTwoSlots_HoldsBothUntilTheLeaseIsDisposed", "A request for two slots takes both together and holds both until the lease is disposed.", TwoSlotsAsync),
		new("Acquire_WithTwoSlotsOnACapacityOfThree_LeavesOneSlotFree", "A request for two slots of three leaves the third for another caller.", TwoSlotsOfThreeAsync),
		new("Acquire_WithTwoSlotsOnACapacityOfOne_GrantsTheOneSlotWithoutWaiting", "A request for more slots than the capacity gets the capacity at once and never waits for slots that cannot exist; the lease says how many it holds.", TwoSlotsOfOneAsync),
		new("Acquire_WithTwoSlotsCalledTwice_NeverLetsEachHoldOneSlotAndWaitForTheOther", "Two requests for two slots of two never each hold one slot and wait for the other's: one of them gets both, the other waits for the whole pair.", NoHalfHoldAsync),
		new("Acquire_WithTwoSlotsWhenTheSecondSlotDoesNotFreeUpInTime_ThrowsBusyAndHoldsNothing", "A request for two slots that cannot get both in time ends with a DeviceBusyException and gives back what it had taken.", TwoSlotsTimeoutAsync),
		new("Acquire_WithTwoSlotsWhenTheCallerCancelsWhileWaiting_ThrowsCancelledAndHoldsNothing", "A request for two slots that is cancelled while it waits for the second slot ends with an OperationCanceledException and gives back what it had taken.", TwoSlotsCancelAsync),
		new("Acquire_EveryGrantOfAKey_GetsAGreaterFenceTokenThanTheOneBefore", "The fencing token of a grant is greater than the token of every earlier grant for the same key, also after the key was released.", FenceIncreasesAsync),
		new("Acquire_ConcurrentGrantsOfAKey_GetUniqueFenceTokens", "Grants for one key that are made at the same time get different fencing tokens.", FenceUniqueAsync),
		new("Acquire_WithATtlAndAFailurePolicy_IsGrantedLikeAnyOtherRequest", "A request with a time-to-live and a failure policy of its own is valid and is granted and released like any other.", TtlAndPolicyAsync),
		new("Lease_WhenTheCoordinatorIgnoresTheTtl_StaysHeldAfterTheTtl", "A coordinator that does not honour the time-to-live keeps a lease until it is disposed, however short the time-to-live is.", IgnoredTtlAsync),
		new("Acquire_WhenTheCoordinatorIgnoresTheFailurePolicy_RefusesAlikeUnderBothPolicies", "A coordinator that does not act on the failure policy grants and refuses alike under both policies.", IgnoredPolicyAsync),
		new("Lease_WhenTheCoordinatorCannotLoseLeases_NeverCancelsTheLostToken", "A coordinator that cannot lose a lease never cancels its lost token, while the lease is held and after it is released.", LostTokenAsync),
		new("Lease_DisposedTwice_ReleasesOnlyOnce", "Disposing a lease again changes nothing: the slot it released is not released twice, so the next holder keeps its slot.", DisposeTwiceAsync),
		new("Lease_DisposedConcurrently_ReleasesOnlyOnce", "A lease that is disposed from many threads at once releases its slots once.", DisposeConcurrentlyAsync),
		new("Acquire_WhenAWaiterTimesOut_LeavesTheHoldersSlotHeld", "A waiter whose wait limit ran out neither takes nor frees the slot of the holder, which stays held until the holder disposes its lease.", WaiterTimesOutAsync),
		new("Acquire_WithANullRequest_ThrowsArgumentNull", "A null request is a programming error and fails with ArgumentNullException.", NullRequestAsync),
		new("Acquire_WithAnInvalidRequest_ThrowsArgumentExceptionAndTakesNothing", "A request that DeviceLeaseRequest.Validate reports as not valid fails with ArgumentException before anything is taken.", InvalidRequestAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<ILeaseCoordinatorContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<ILeaseCoordinatorContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no lease coordinator contract scenario named '{name}'.", nameof(name));
	}

	// A new key for every scenario, so that a coordinator over a shared store does not see what an earlier run left in it. The device part is lower case, which the case scenario relies on.
	private static string NewKey(string device) => $"{device}-{Guid.NewGuid():N}:22";

	// A request that does not wait unless the scenario says so, so that a scenario never waits by accident.
	private static DeviceLeaseRequest Request(string key, int capacity = 1, int slots = 1, TimeSpan? wait = null) =>
		new() { Key = key, Capacity = capacity, Slots = slots, WaitTimeout = wait ?? TimeSpan.Zero };

	// The longest a call may take before the coordinator is taken for hung: a shared coordinator reaches a store, so it gets longer.
	private static TimeSpan Bound(ILeaseCoordinatorContractHarness harness) => harness.Capabilities.IsSharedAcrossProcesses ? _sharedBound : _bound;

	// The wait limit that a scenario lets run out: seconds on a fake clock, a fraction of a second on the real one.
	private static TimeSpan Limit(ILeaseCoordinatorContractHarness harness) => harness.Capabilities.WaitsInRealTime ? _realLimit : _fakeLimit;

	// The clock the scenario advances. A coordinator that does not wait in real time must be given one, or the scenarios that let time pass cannot run.
	private static ManualTimeProvider Clock(ILeaseCoordinatorContractHarness harness) =>
		harness.TimeProvider as ManualTimeProvider ?? throw ContractCheck.NotApplicable("The coordinator does not wait in real time and its harness supplies no ManualTimeProvider, so the scenario cannot let time pass.");

	// Ends the scenario as not applicable, before it takes anything, when it needs a clock it cannot advance.
	private static void RequireClock(ILeaseCoordinatorContractHarness harness)
	{
		if (!harness.Capabilities.WaitsInRealTime)
		{
			_ = Clock(harness);
		}
	}

	// Starts a request and returns the task of its answer. The call is made before the method returns, and an exception of the coordinator, also one thrown before its first await, ends up in the task.
	private static async Task<DeviceLease> BeginAcquireAsync(ILeaseCoordinatorContractHarness harness, DeviceLeaseRequest request, CancellationToken cancellationToken) =>
		await harness.Coordinator.AcquireAsync(request, cancellationToken).ConfigureAwait(false);

	// Waits for the answer of a request that has to be granted. A refusal or another failure of the coordinator is a violation of the contract, not a failure of the scenario.
	private static async Task<DeviceLease> GrantedAsync(ILeaseCoordinatorContractHarness harness, Task<DeviceLease> pending, string subject, CancellationToken cancellationToken)
	{
		try
		{
			return await ContractCheck.CompletesWithinAsync(pending, Bound(harness), subject, cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceBusyException busy)
		{
			throw new ContractViolationException($"{subject}: the coordinator reported the device busy, but the slots were free.", busy);
		}
		catch (Exception failure) when (failure is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw new ContractViolationException($"{subject}: expected a lease but {failure.GetType().Name} was thrown.", failure);
		}
	}

	private static Task<DeviceLease> GrantAsync(ILeaseCoordinatorContractHarness harness, DeviceLeaseRequest request, string subject, CancellationToken cancellationToken) =>
		GrantedAsync(harness, BeginAcquireAsync(harness, request, cancellationToken), subject, cancellationToken);

	// Asserts that a request is refused as busy at once; a lease that it is granted by mistake is given back.
	private static Task<DeviceBusyException> BusyAsync(ILeaseCoordinatorContractHarness harness, DeviceLeaseRequest request, string subject, CancellationToken cancellationToken) =>
		BusyOfAsync(harness, BeginAcquireAsync(harness, request, cancellationToken), subject, cancellationToken);

	// Asserts that a request that was started ends with a DeviceBusyException.
	private static Task<DeviceBusyException> BusyOfAsync(ILeaseCoordinatorContractHarness harness, Task<DeviceLease> pending, string subject, CancellationToken cancellationToken) =>
		ContractCheck.ThrowsWithinAsync<DeviceBusyException>(
			async () =>
			{
				DeviceLease granted = await pending.ConfigureAwait(false);
				await using ConfiguredAsyncDisposable grantedDisposal = granted.ConfigureAwait(false);
			},
			Bound(harness),
			subject,
			cancellationToken);

	// Asserts that a request that was started ends with an OperationCanceledException.
	private static Task<OperationCanceledException> CancelledOfAsync(ILeaseCoordinatorContractHarness harness, Task<DeviceLease> pending, string subject, CancellationToken cancellationToken) =>
		ContractCheck.ThrowsWithinAsync<OperationCanceledException>(
			async () =>
			{
				DeviceLease granted = await pending.ConfigureAwait(false);
				await using ConfiguredAsyncDisposable grantedDisposal = granted.ConfigureAwait(false);
			},
			Bound(harness),
			subject,
			cancellationToken);

	// Lets a moment pass and asserts that a request that has to wait is still waiting. With a wait limit that runs in real time the check is left out when the limit is short, because the limit can run out
	// while the scenario looks; the scenario measures when the wait ended instead (see ExpectNotEndedBeforeHalfTheLimit).
	private static async Task ExpectPendingAsync(ILeaseCoordinatorContractHarness harness, Task pending, string subject, CancellationToken cancellationToken, bool limited = false)
	{
		if (harness.Capabilities.WaitsInRealTime)
		{
			if (limited)
			{
				return;
			}

			await Task.Delay(_realSettle, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await Task.Yield();
		}

		ContractCheck.False(pending.IsCompleted, $"{subject} was answered while it had to wait.");
	}

	// Takes the time at which a wait that the scenario will let run out begins. The real clock of the machine is the reference, because a coordinator that waits in real time waits on it.
	private static long BeginMeasuringWait() => TimeProvider.System.GetTimestamp();

	// Asserts that a wait with a limit did not end before half of the limit had passed, for a coordinator that waits in real time; on a fake clock the scenario asserts this while it advances the clock. The bound is half
	// of the limit, so a timer that fires a little early or a scheduler that is late never fails a coordinator that waited: only a wait that was given up on at once (or one that read the limit in the wrong unit) is found.
	private static void ExpectNotEndedBeforeHalfTheLimit(ILeaseCoordinatorContractHarness harness, long begun, TimeSpan limit)
	{
		if (harness.Capabilities.WaitsInRealTime)
		{
			ContractCheck.True(TimeProvider.System.GetElapsedTime(begun) >= limit / 2, "The request gave up before half of its wait limit.");
		}
	}

	// Lets the wait limit of a request run out: advances the fake clock until the request ends, or leaves it to the real clock.
	private static async Task RunOutAsync(ILeaseCoordinatorContractHarness harness, Task pending, TimeSpan limit)
	{
		if (!harness.Capabilities.WaitsInRealTime)
		{
			await Clock(harness).AdvanceUntilCompletedAsync(pending, limit, 1_000).ConfigureAwait(false);
		}
	}

	// Lets time pass for the coordinator: advances the fake clock, or waits in real time.
	private static async Task ElapseAsync(ILeaseCoordinatorContractHarness harness, TimeSpan fakeDuration, TimeSpan realDuration, CancellationToken cancellationToken)
	{
		if (harness.Capabilities.WaitsInRealTime)
		{
			await Task.Delay(realDuration, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			Clock(harness).Advance(fakeDuration);
			await Task.Yield();
		}
	}
}
