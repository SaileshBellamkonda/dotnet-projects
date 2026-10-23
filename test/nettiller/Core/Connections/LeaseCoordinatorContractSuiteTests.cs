// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the lease coordinator contract suite itself: a coordinator that breaks a clause fails the scenarios of that clause, by name; every scenario is the target of some broken coordinator, so none can never fail,
/// except the two that the lease type guards itself; a scenario that a capability of the harness rules out is reported as not applicable and not as passed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LeaseCoordinatorContractSuiteTests
{
	private const string WAITS = "Acquire_WhenTheSlotIsHeld_WaitsUntilItIsReleased";

	private const string CAPACITY_TWO = "Acquire_WithCapacityTwo_AllowsTwoHoldersAndBlocksTheThird";

	private const string TTL = "Lease_WhenTheCoordinatorIgnoresTheTtl_StaysHeldAfterTheTtl";

	private const string POLICY = "Acquire_WhenTheCoordinatorIgnoresTheFailurePolicy_RefusesAlikeUnderBothPolicies";

	private const string LOST = "Lease_WhenTheCoordinatorCannotLoseLeases_NeverCancelsTheLostToken";

	private const string TIMEOUT = "Acquire_WhenNoSlotFreesUpInTime_ThrowsDeviceBusyException";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// The two scenarios that no coordinator can fail through the lease it returns: DeviceLease runs the release of a lease once, whoever disposes it and however often (Interlocked.Exchange), and DeviceLeaseTests pin that
	// guard. They fail only when a coordinator over-grants, at their closing check of a busy device, which GrantsBeyondCapacity does without targeting them.
	private static readonly string[] _guardedByTheLease = ["Lease_DisposedTwice_ReleasesOnlyOnce", "Lease_DisposedConcurrently_ReleasesOnlyOnce"];

	// For each fault, the scenarios that the suite must fail for a coordinator that has it: the scenarios of the clause the fault breaks.
	private static readonly (LeaseFault Fault, string[] Scenarios)[] _failures =
	[
		(LeaseFault.GrantsBeyondCapacity, [WAITS, CAPACITY_TWO, "Acquire_ForTheSameKeyInDifferentCase_SharesOneSlot", "Acquire_WhileTheKeyIsHeld_KeepsTheCapacityOfTheFirstRequest", "Acquire_WithZeroTimeoutAndATakenSlot_ThrowsDeviceBusyException"]),
		(LeaseFault.CaseSensitiveKeys, ["Acquire_ForTheSameKeyInDifferentCase_SharesOneSlot"]),
		(LeaseFault.OneKeyForAllDevices, ["Acquire_ForDifferentKeys_DoesNotBlock"]),
		(LeaseFault.ConstantFenceToken, ["Acquire_EveryGrantOfAKey_GetsAGreaterFenceTokenThanTheOneBefore", "Acquire_ConcurrentGrantsOfAKey_GetUniqueFenceTokens"]),
		(LeaseFault.ThrowsInsteadOfBusy, [TIMEOUT, "Acquire_WithZeroTimeoutAndATakenSlot_ThrowsDeviceBusyException", "Acquire_WithTwoSlotsWhenTheSecondSlotDoesNotFreeUpInTime_ThrowsBusyAndHoldsNothing", "Acquire_WhenAWaiterTimesOut_LeavesTheHoldersSlotHeld"]),
		(LeaseFault.LeaksOnCancellation, ["Acquire_WhenTheCallerCancels_ThrowsOperationCanceledAndHoldsNothing", "Acquire_WithTwoSlotsWhenTheCallerCancelsWhileWaiting_ThrowsCancelledAndHoldsNothing"]),
		(LeaseFault.IgnoresACancelledTokenOnEntry, ["Acquire_WithACancelledToken_ThrowsWithoutTakingASlot"]),
		(LeaseFault.ExpiresAfterTheTtl, [TTL, LOST]),
		(LeaseFault.AcceptsANullRequest, ["Acquire_WithANullRequest_ThrowsArgumentNull"]),
		(LeaseFault.AcceptsAnInvalidRequest, ["Acquire_WithAnInvalidRequest_ThrowsArgumentExceptionAndTakesNothing"]),
		(LeaseFault.AlwaysBusy, ["Acquire_OnAFreeDevice_GrantsALeaseForTheKey"]),
		(LeaseFault.RejectsANonDefaultTtl, ["Acquire_WithATtlAndAFailurePolicy_IsGrantedLikeAnyOtherRequest"]),
		(LeaseFault.FailurePolicyChangesTheKey, [POLICY]),
		(LeaseFault.GrantsSlotsWithoutTakingThem, ["Acquire_WithTwoSlots_HoldsBothUntilTheLeaseIsDisposed", "Acquire_WithTwoSlotsOnACapacityOfThree_LeavesOneSlotFree", "Acquire_WithTwoSlotsOnACapacityOfOne_GrantsTheOneSlotWithoutWaiting"]),
		(LeaseFault.RemembersTheFirstCapacity, ["Acquire_AfterEveryLeaseIsReleased_UsesTheNewCallersCapacity"]),
		(LeaseFault.GivesUpAtOnceOnAnInfiniteWait, ["Acquire_WithInfiniteTimeout_WaitsUntilTheSlotIsReleased"]),
		(LeaseFault.TakesTheSlotsOfAPairOneAtATime, ["Acquire_WithTwoSlotsCalledTwice_NeverLetsEachHoldOneSlotAndWaitForTheOther"]),
	];

	/// <summary>Gets, for each fault, the scenarios that the suite must fail for a coordinator that has it.</summary>
	/// <returns>The fault and the names of the scenarios.</returns>
	public static TheoryData<string, string[]> Failures()
	{
		TheoryData<string, string[]> data = [];
		foreach ((LeaseFault fault, string[] scenarios) in _failures)
		{
			data.Add(fault.ToString(), scenarios);
		}

		return data;
	}

	// A scenario that ends with anything but a pass has an exception here; null is a pass.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The test exists to record whatever a scenario throws for a broken coordinator.")]
	private static async Task<Dictionary<string, Exception?>> RunAllAsync(Func<LeaseCoordinatorContractHarness> create)
	{
		Dictionary<string, Exception?> outcomes = [];
		foreach (ContractScenario<ILeaseCoordinatorContractHarness> scenario in LeaseCoordinatorContractScenarios.All)
		{
			await using LeaseCoordinatorContractHarness harness = create();
			try
			{
				await scenario.RunAsync(harness, Ct);
				outcomes[scenario.Name] = null;
			}
			catch (Exception failure)
			{
				outcomes[scenario.Name] = failure;
			}
		}

		return outcomes;
	}

	#region Broken coordinators fail

	/// <summary>
	/// Verifies that a coordinator that grants more slots than the capacity allows fails the suite, and that the failure names the scenario of the clause it breaks.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Scenario_OnACoordinatorThatGrantsBeyondItsCapacity_FailsAndNamesItself()
	{
		// Arrange
		await using LeaseCoordinatorContractHarness harness = LeaseCoordinatorContractHarness.Faulty(LeaseFault.GrantsBeyondCapacity);

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => LeaseCoordinatorContractScenarios.Find(CAPACITY_TWO).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(CAPACITY_TWO + ": ", violation.Message, StringComparison.Ordinal);
		Assert.Contains("busy", violation.Message, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that each broken coordinator fails the scenarios of the clauses it breaks, and that every failure is a contract violation whose message starts with the name of its scenario.
	/// </summary>
	/// <param name="fault">The name of the fault that breaks the coordinator.</param>
	/// <param name="scenarios">The scenarios that must fail.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Suite_OnABrokenCoordinator_FailsTheScenariosOfTheBrokenClause_ByName(string fault, string[] scenarios)
	{
		ArgumentNullException.ThrowIfNull(scenarios);

		// Act
		Dictionary<string, Exception?> outcomes = await RunAllAsync(() => LeaseCoordinatorContractHarness.Faulty(Enum.Parse<LeaseFault>(fault)));

		// Assert
		foreach (string name in scenarios)
		{
			ContractViolationException violation = Assert.IsType<ContractViolationException>(outcomes[name]);
			Assert.StartsWith(name + ": ", violation.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that every scenario of the suite is the target of at least one broken coordinator, that is, is named in the table of faults above, and so is checked to fail for a fault of its own clause (that fault fails the
	/// scenario by name, in the test above). The check is not "fails for some fault": a coordinator that reports every device busy fails every scenario that begins with a grant, whatever the scenario asserts. The two
	/// scenarios that <c>DeviceLease</c> guards itself are the only exception, and the table names no other scenario that does not exist.
	/// </summary>
	[Fact]
	public void EveryScenario_IsTargetedByABrokenCoordinator_ExceptTheTwoTheLeaseGuardsItself()
	{
		// Arrange
		string[] all = [.. LeaseCoordinatorContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];
		string[] targeted = [.. _failures.SelectMany(static entry => entry.Scenarios).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Act
		string[] untargeted = [.. all.Except(targeted, StringComparer.Ordinal).Except(_guardedByTheLease, StringComparer.Ordinal)];

		// Assert
		Assert.Empty(untargeted);
		Assert.Empty(targeted.Except(all, StringComparer.Ordinal));
		Assert.Empty(_guardedByTheLease.Except(all, StringComparer.Ordinal));
		Assert.Empty(_guardedByTheLease.Intersect(targeted, StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the table of faults names every fault, so that a fault that is added to the enum and not to the table is noticed: the faults of the table are all the faults but <see cref="LeaseFault.None"/>, once each.
	/// </summary>
	[Fact]
	public void EveryFault_HasAnEntryInTheTableOfFailures()
	{
		// Arrange
		LeaseFault[] expected = [.. Enum.GetValues<LeaseFault>().Where(static fault => fault != LeaseFault.None).Order()];

		// Act
		LeaseFault[] tabled = [.. _failures.Select(static entry => entry.Fault).Order()];

		// Assert
		Assert.Equal(expected, tabled);
	}

	/// <summary>
	/// Verifies the control of the tests above: the same coordinator without a fault passes every scenario, and none is reported as not applicable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Suite_OnACoordinatorWithoutAFault_PassesEveryScenario()
	{
		// Act
		Dictionary<string, Exception?> outcomes = await RunAllAsync(() => LeaseCoordinatorContractHarness.Faulty(LeaseFault.None));

		// Assert
		Assert.Equal(LeaseCoordinatorContractScenarios.All.Count, outcomes.Count);
		Assert.All(outcomes, static outcome => Assert.True(outcome.Value is null, $"{outcome.Key}: {outcome.Value}"));
	}

	#endregion

	#region Not applicable

	/// <summary>
	/// Verifies that a scenario that a capability of the harness rules out is reported as not applicable, with the reason, and not as passed: a coordinator that honours the time-to-live, honours the failure policy, or can
	/// lose a lease has other behaviour than the scenario checks.
	/// </summary>
	/// <param name="scenario">The scenario.</param>
	/// <param name="capabilities">The capabilities that rule it out.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(RuledOut))]
	public async Task Scenario_WhenACapabilityRulesItOut_IsNotApplicable(string scenario, LeaseCoordinatorContractCapabilities capabilities)
	{
		// Arrange
		ManualTimeProvider clock = new();
		await using LeaseCoordinatorContractHarness harness = new(new InProcessDeviceLeaseCoordinator(clock), clock, capabilities);

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => LeaseCoordinatorContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.False(string.IsNullOrWhiteSpace(skipped.Message));
	}

	/// <summary>Gets the scenarios that a capability rules out, with the capabilities.</summary>
	/// <returns>The name of the scenario and the capabilities of the harness.</returns>
	public static TheoryData<string, LeaseCoordinatorContractCapabilities> RuledOut() => new()
	{
		{ TTL, Capabilities(honoursTtl: true) },
		{ POLICY, Capabilities(honoursFailurePolicy: true) },
		{ LOST, Capabilities(canLoseLease: true) },
	};

	private static LeaseCoordinatorContractCapabilities Capabilities(bool honoursTtl = false, bool honoursFailurePolicy = false, bool canLoseLease = false) => new()
	{
		HonoursTtl = honoursTtl,
		HonoursFailurePolicy = honoursFailurePolicy,
		CanLoseLease = canLoseLease,
		IsSharedAcrossProcesses = false,
		WaitsInRealTime = false,
	};

	/// <summary>
	/// Verifies that a harness that says its coordinator does not wait in real time, and does not supply a clock the scenarios can advance, gets the scenarios that need the clock reported as not applicable and not as a hang or a pass.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Scenario_ThatNeedsAClockTheHarnessCannotAdvance_IsNotApplicable()
	{
		// Arrange
		await using LeaseCoordinatorContractHarness harness = new(new InProcessDeviceLeaseCoordinator(TimeProvider.System), TimeProvider.System, LeaseCoordinatorContractHarness.InProcessCapabilities(realTime: false));

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => LeaseCoordinatorContractScenarios.Find(TIMEOUT).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("ManualTimeProvider", skipped.Message, StringComparison.Ordinal);
	}

	#endregion

	#region The list of scenarios

	/// <summary>
	/// Verifies that every scenario can be found by its name, and that an unknown, blank or missing name is refused.
	/// </summary>
	[Fact]
	public void Find_ReturnsTheScenarioOfTheName_AndRefusesAnyOtherName()
	{
		// Act and Assert
		foreach (ContractScenario<ILeaseCoordinatorContractHarness> scenario in LeaseCoordinatorContractScenarios.All)
		{
			Assert.Same(scenario, LeaseCoordinatorContractScenarios.Find(scenario.Name));
		}

		_ = Assert.Throws<ArgumentException>(static () => LeaseCoordinatorContractScenarios.Find("No_Such_Scenario"));
		_ = Assert.Throws<ArgumentException>(static () => LeaseCoordinatorContractScenarios.Find(" "));
		_ = Assert.Throws<ArgumentNullException>(static () => LeaseCoordinatorContractScenarios.Find(null!));
	}

	/// <summary>
	/// Verifies that a harness that states nothing is taken for a coordinator that shares leases through a store: it honours the time-to-live and the failure policy, can lose a lease, is shared and waits in real time.
	/// </summary>
	[Fact]
	public void Capabilities_ByDefault_DescribeACoordinatorOverAStore()
	{
		// Act
		LeaseCoordinatorContractCapabilities capabilities = new();

		// Assert
		Assert.True(capabilities.HonoursTtl);
		Assert.True(capabilities.HonoursFailurePolicy);
		Assert.True(capabilities.CanLoseLease);
		Assert.True(capabilities.IsSharedAcrossProcesses);
		Assert.True(capabilities.WaitsInRealTime);
	}

	#endregion
}
