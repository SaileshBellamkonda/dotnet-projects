// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IDeviceLeaseStore"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the store side of the lease seam as <see cref="IDeviceLeaseStore"/> documents it: a claim is answered at once, granted or busy, and a busy answer holds nothing; the first claim for a free key fixes the capacity while the
/// key is held; the slots of one claim are granted together or not at all, and a claim for more slots than the capacity gets the capacity; claims that arrive at the same time never take more slots than the capacity; keys do
/// not interfere; the fencing token of a grant is at least 1 and greater than the one of every earlier grant of the key, also after a release and after a lapse, and unique among grants made at the same time; a grant lapses when its time-to-live runs out on the clock of the store and frees its slots; a renewal extends a
/// live grant from now and refuses a lapsed, released or taken one; a release frees the slots once and never frees the slots of a later holder; and a claim or a grant that is null, or a claim that is not valid, is refused before
/// anything is taken.
/// </para>
/// <para>
/// The scenarios do not check what is particular to one implementation: how a store lays out its state, whether it grants less than the time-to-live that was claimed, or whether it gives a hint when to ask again, beyond that the hint
/// is not negative. A call is always bounded, so a store that hangs fails the scenario with a message instead of hanging the run. The set uses no reflection and no test framework; an adapter of the test framework in use runs each scenario as a test of the same name.
/// </para>
/// </remarks>
public static partial class LeaseStoreContractScenarios
{
	private const int CONCURRENT_CALLERS = 32;

	// The longest key of a claim.
	private const int MAX_KEY_LENGTH = 512;

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _sharedBound = TimeSpan.FromMinutes(2);

	private static readonly TimeSpan _fakeTtl = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _realTtl = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan _longTtl = TimeSpan.FromMinutes(5);

	/// <summary>Lists the scenarios of the lease store contract.</summary>
	/// <value>The scenarios, in the order of the contract: claims and capacity, several slots, fencing, expiry, arguments, renewal, release.</value>
	public static IReadOnlyList<ContractScenario<ILeaseStoreContractHarness>> All { get; } =
	[
		new("TryAcquire_OnAFreeKey_GrantsTheClaimedSlotsAndTtl", "A claim for a free key is granted at once, with a grant for the key of the claim, the one slot it asked for, and a time-to-live that is positive and not longer than the one claimed.", FreeKeyAsync),
		new("TryAcquire_WhenNoRoom_ReturnsBusyWithoutWaiting", "A claim that does not fit is answered busy at once, without a grant and with a hint that is not negative, and it takes nothing.", NoRoomAsync),
		new("TryAcquire_WithCapacityTwo_GrantsTwoAndRefusesTheThird", "The capacity of the claim is the number of simultaneous holders: the second claim is granted, the third is busy until a grant is released.", CapacityTwoAsync),
		new("TryAcquire_WithMoreSlotsThanCapacity_GrantsTheCapacity", "A claim for more slots than the capacity gets the capacity at once and never waits for slots that cannot exist; the grant says how many it holds.", MoreSlotsThanCapacityAsync),
		new("TryAcquire_WithTwoSlots_TakesBothOrNone", "A claim for two slots takes both together; when only one is free it is answered busy and takes neither.", BothOrNoneAsync),
		new("TryAcquire_WhileHeld_KeepsTheCapacityOfTheFirstClaim", "While a grant of a key is held, the capacity of the claim that was granted first stays: a later claim with a larger capacity gets no more slots.", FirstCapacityAsync),
		new("TryAcquire_AfterEveryGrantWasReleased_UsesTheNewCapacity", "When no grant of a key is held any more, the capacity of the next claim is the one that counts.", NewCapacityAfterReleaseAsync),
		new("TryAcquire_ForDifferentKeys_DoesNotInterfere", "Devices with different keys do not limit each other.", DifferentKeysAsync),
		new("TryAcquire_WithAProtocolQualifiedKey_IsIndependentOfTheBareIdentity", "A key that adds a protocol to the identity of a device is a key of its own, limited apart from the identity alone.", ProtocolQualifiedKeyAsync),
		new("TryAcquire_WithA512CharacterKey_IsAccepted", "A key of 512 characters, the longest that a claim holds, is taken and limited like any other.", LongestKeyAsync),
		new("TryAcquire_WithTwoKeysSharingAPrefix_DoNotInterfere", "Keys that differ only in their last character are different keys, however long they are.", SharedPrefixAsync),
		new("TryAcquire_EveryGrantOfAKey_GetsAGreaterFenceThanTheOneBefore", "The fencing token of a grant is at least 1 (0 is the token of a lease that no store gave) and greater than the token of every earlier grant for the same key, also after the key was released.", FenceIncreasesAsync),
		new("TryAcquire_ConcurrentGrants_GetUniqueFences", "Grants that are made at the same time get different fencing tokens.", FenceUniqueAsync),
		new("TryAcquire_ConcurrentClaims_NeverTakeMoreThanTheCapacity", "Claims that are made at the same time for one key take no more slots than its capacity: with a capacity of one exactly one claim is granted, with a capacity of four exactly four, and every other claim is busy and holds nothing.", ConcurrentCapacityAsync),
		new("TryAcquire_AfterTheTtlRanOut_ReclaimsTheSlotsWithAGreaterFence", "A grant that is not renewed lapses when its time-to-live runs out on the clock of the store: the next claim is granted, with a fencing token greater than the lapsed grant's.", TtlRanOutAsync),
		new("TryAcquire_WithACancelledToken_ThrowsAndTakesNothing", "A token that is cancelled before the call is a cancellation, even when there is room, and the call takes nothing.", CancelledTokenAsync),
		new("TryAcquire_WithANullClaim_ThrowsArgumentNull", "A null claim is a programming error and fails with ArgumentNullException.", NullClaimAsync),
		new("TryAcquire_WithAnInvalidClaim_ThrowsArgumentExceptionAndTakesNothing", "A claim that DeviceLeaseClaim.Validate reports as not valid fails with ArgumentException before anything is taken.", InvalidClaimAsync),
		new("Renew_BeforeTheTtlRunsOut_ReturnsTrueAndExtendsFromNow", "A renewal of a live grant answers true and extends the grant from the time of the renewal, so the grant outlives its first time-to-live.", RenewExtendsAsync),
		new("Renew_AfterTheTtlRanOut_ReturnsFalseEvenIfNobodyElseHoldsTheSlots", "A renewal of a grant that lapsed answers false, although no other holder took its slots; the slots are free again.", RenewAfterLapseAsync),
		new("Renew_AfterAnotherHolderTookTheSlots_ReturnsFalse", "A renewal of a grant whose slots another holder took after it lapsed answers false and does not disturb the new holder.", RenewAfterTakenAsync),
		new("Renew_ForAReleasedGrant_ReturnsFalse", "A renewal of a grant that was released answers false.", RenewReleasedAsync),
		new("Renew_WithANullGrant_ThrowsArgumentNull", "A null grant is a programming error and fails with ArgumentNullException.", RenewNullAsync),
		new("Release_FreesTheSlots", "A release gives the slots of the grant back, so the next claim is granted.", ReleaseFreesAsync),
		new("Release_Twice_FreesOnce", "Releasing a grant again changes nothing: the slots it released are not released twice, so the next holder keeps its slot.", ReleaseTwiceAsync),
		new("Release_OfALapsedGrant_DoesNotFreeASuccessorsSlots", "Releasing a grant that lapsed frees nothing of the holder that took its slots after it.", ReleaseLapsedAsync),
		new("Release_WithANullGrant_ThrowsArgumentNull", "A null grant is a programming error and fails with ArgumentNullException.", ReleaseNullAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<ILeaseStoreContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<ILeaseStoreContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no lease store contract scenario named '{name}'.", nameof(name));
	}

	// A new key for every scenario, so that a store that keeps its table in a shared system does not see what an earlier run left in it. A store compares keys ordinally, so the scenarios never rely on case.
	private static string NewKey(string device) => $"{device}-{Guid.NewGuid():N}:22".ToUpperInvariant();

	// A claim with a time-to-live that outlasts every scenario that does not let time pass.
	private static DeviceLeaseClaim Claim(string key, int capacity = 1, int slots = 1) => new() { Key = key, Capacity = capacity, Slots = slots, Ttl = _longTtl };

	// A claim whose grant lapses within the scenario: seconds on a fake clock that the scenario advances, a second on the real one.
	private static DeviceLeaseClaim ShortClaim(ILeaseStoreContractHarness harness, string key, int capacity = 1, int slots = 1) =>
		new() { Key = key, Capacity = capacity, Slots = slots, Ttl = ShortTtl(harness) };

	private static TimeSpan ShortTtl(ILeaseStoreContractHarness harness) => harness.Capabilities.ExpiresInRealTime ? _realTtl : _fakeTtl;

	// The longest a call may take before the store is taken for hung: a shared store reaches another system, so it gets longer.
	private static TimeSpan Bound(ILeaseStoreContractHarness harness) => harness.Capabilities.IsSharedAcrossProcesses ? _sharedBound : _bound;

	// The clock the scenario advances. A store that does not expire on the real clock must be given one, or the scenarios that let time pass cannot run.
	private static ManualTimeProvider Clock(ILeaseStoreContractHarness harness) =>
		harness.TimeProvider as ManualTimeProvider ?? throw ContractCheck.NotApplicable("The store does not expire grants on the real clock and its harness supplies no ManualTimeProvider, so the scenario cannot let a grant lapse.");

	// Ends the scenario as not applicable, before it takes anything, when it needs a clock it cannot advance.
	private static void RequireClock(ILeaseStoreContractHarness harness)
	{
		if (!harness.Capabilities.ExpiresInRealTime)
		{
			_ = Clock(harness);
		}
	}

	// Lets time pass for the store: advances the fake clock, or waits in real time.
	private static async Task ElapseAsync(ILeaseStoreContractHarness harness, TimeSpan duration, CancellationToken cancellationToken)
	{
		if (harness.Capabilities.ExpiresInRealTime)
		{
			await Task.Delay(duration, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			Clock(harness).Advance(duration);
			await Task.Yield();
		}
	}

	// Asks the store, bounded. An exception of the store is a violation of the contract, not a failure of the scenario; a cancellation stays a cancellation.
	private static async Task<DeviceLeaseAcquisition> AskAsync(ILeaseStoreContractHarness harness, DeviceLeaseClaim claim, string subject, CancellationToken cancellationToken)
	{
		try
		{
			return await ContractCheck.CompletesWithinAsync(StartAsk(harness, claim, cancellationToken), Bound(harness), subject, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception failure) when (failure is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw new ContractViolationException($"{subject}: expected an answer but {failure.GetType().Name} was thrown.", failure);
		}
	}

	// The call is made before the method returns, and an exception of the store, also one thrown before its first await, ends up in the task.
	private static async Task<DeviceLeaseAcquisition> StartAsk(ILeaseStoreContractHarness harness, DeviceLeaseClaim claim, CancellationToken cancellationToken) =>
		await harness.Store.TryAcquireAsync(claim, cancellationToken).ConfigureAwait(false);

	// Asks for slots that have to be granted and checks the grant against the claim.
	private static async Task<DeviceLeaseGrant> GrantedAsync(ILeaseStoreContractHarness harness, DeviceLeaseClaim claim, string subject, CancellationToken cancellationToken)
	{
		DeviceLeaseAcquisition answer = await AskAsync(harness, claim, subject, cancellationToken).ConfigureAwait(false);
		ContractCheck.True(answer.Status == DeviceLeaseAcquisitionStatus.Granted, $"{subject}: the store answered busy, but there was room.");
		DeviceLeaseGrant grant = ContractCheck.NotNull(answer.Grant, $"{subject}: the grant of a granted answer");
		ContractCheck.True(string.Equals(claim.Key, grant.Key, StringComparison.Ordinal), $"{subject}: the grant is for the key '{grant.Key}', not for the key that was claimed ('{claim.Key}').");
		ContractCheck.True(grant.Slots >= 1 && grant.Slots <= claim.Slots, $"{subject}: the grant holds {grant.Slots} slot(s), but the claim was for {claim.Slots}.");
		ContractCheck.True(grant.Ttl > TimeSpan.Zero && grant.Ttl <= claim.Ttl, $"{subject}: the time-to-live of the grant is {grant.Ttl}, which is not positive and at most the one claimed ({claim.Ttl}).");
		ContractCheck.True(grant.FenceToken >= 1, $"{subject}: the fencing token of the grant is {grant.FenceToken}, but a store gives tokens of at least 1 (0 is the token of a lease that no store gave).");
		return grant;
	}

	// Asks for slots that must not be granted, and checks the shape of a busy answer. A grant that the store gives by mistake is released.
	private static async Task<DeviceLeaseAcquisition> BusyAsync(ILeaseStoreContractHarness harness, DeviceLeaseClaim claim, string subject, CancellationToken cancellationToken)
	{
		DeviceLeaseAcquisition answer = await AskAsync(harness, claim, subject, cancellationToken).ConfigureAwait(false);
		if (answer.Status == DeviceLeaseAcquisitionStatus.Granted || answer.Grant is not null)
		{
			if (answer.Grant is not null)
			{
				await harness.Store.ReleaseAsync(answer.Grant, CancellationToken.None).ConfigureAwait(false);
			}

			throw new ContractViolationException($"{subject}: the store granted slots that were not free.");
		}

		ContractCheck.True(answer.Status == DeviceLeaseAcquisitionStatus.Busy, $"{subject}: the store answered {answer.Status}, not busy.");
		ContractCheck.True(answer.RetryAfter is null || answer.RetryAfter >= TimeSpan.Zero, $"{subject}: the hint when to ask again is negative.");
		return answer;
	}

	// Renews and returns the answer; an exception of the store is a violation.
	private static async Task<bool> RenewedAsync(ILeaseStoreContractHarness harness, DeviceLeaseGrant grant, string subject, CancellationToken cancellationToken)
	{
		try
		{
			return await ContractCheck.CompletesWithinAsync(StartRenew(harness, grant, cancellationToken), Bound(harness), subject, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception failure) when (failure is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw new ContractViolationException($"{subject}: expected an answer but {failure.GetType().Name} was thrown.", failure);
		}
	}

	private static async Task<bool> StartRenew(ILeaseStoreContractHarness harness, DeviceLeaseGrant grant, CancellationToken cancellationToken) =>
		await harness.Store.RenewAsync(grant, cancellationToken).ConfigureAwait(false);

	// Releases and checks that the call returns; an exception of the store is a violation.
	private static async Task ReleasedAsync(ILeaseStoreContractHarness harness, DeviceLeaseGrant grant, string subject, CancellationToken cancellationToken)
	{
		try
		{
			await ContractCheck.CompletesWithinAsync(StartRelease(harness, grant, cancellationToken), Bound(harness), subject, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception failure) when (failure is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw new ContractViolationException($"{subject}: expected the slots to be released but {failure.GetType().Name} was thrown.", failure);
		}
	}

	private static async Task StartRelease(ILeaseStoreContractHarness harness, DeviceLeaseGrant grant, CancellationToken cancellationToken) =>
		await harness.Store.ReleaseAsync(grant, cancellationToken).ConfigureAwait(false);
}
