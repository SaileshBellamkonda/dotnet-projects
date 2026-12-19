// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the lease store contract suite itself: a store that breaks a clause fails the scenarios of that clause, by name; every scenario is the target of some broken store, so none can never fail; a scenario that
/// needs a clock the harness cannot advance is reported as not applicable and not as passed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LeaseStoreContractSuiteTests
{
	private const string TTL_RAN_OUT = "TryAcquire_AfterTheTtlRanOut_ReclaimsTheSlotsWithAGreaterFence";

	private const string RENEW_EXTENDS = "Renew_BeforeTheTtlRunsOut_ReturnsTrueAndExtendsFromNow";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// For each fault, the scenarios that the suite must fail for a store that has it: the scenarios of the clause the fault breaks. Together they name every scenario of the suite.
	private static readonly (LeaseStoreFault Fault, string[] Scenarios)[] _failures =
	[
		(LeaseStoreFault.AlwaysBusy, ["TryAcquire_OnAFreeKey_GrantsTheClaimedSlotsAndTtl"]),
		(LeaseStoreFault.GrantsBeyondCapacity, ["TryAcquire_WhenNoRoom_ReturnsBusyWithoutWaiting", "TryAcquire_WithCapacityTwo_GrantsTwoAndRefusesTheThird", "TryAcquire_WhileHeld_KeepsTheCapacityOfTheFirstClaim", "TryAcquire_AfterEveryGrantWasReleased_UsesTheNewCapacity"]),
		(LeaseStoreFault.RefusesMoreSlotsThanCapacity, ["TryAcquire_WithMoreSlotsThanCapacity_GrantsTheCapacity"]),
		(LeaseStoreFault.GrantsPartOfAPair, ["TryAcquire_WithTwoSlots_TakesBothOrNone"]),
		(LeaseStoreFault.RemembersTheFirstCapacity, ["TryAcquire_AfterEveryGrantWasReleased_UsesTheNewCapacity"]),
		(LeaseStoreFault.OneKeyForAllDevices, ["TryAcquire_ForDifferentKeys_DoesNotInterfere"]),
		(LeaseStoreFault.ConstantFence, ["TryAcquire_EveryGrantOfAKey_GetsAGreaterFenceThanTheOneBefore", "TryAcquire_ConcurrentGrants_GetUniqueFences", TTL_RAN_OUT]),
		(LeaseStoreFault.IgnoresTheTtl, [TTL_RAN_OUT, "Renew_AfterTheTtlRanOut_ReturnsFalseEvenIfNobodyElseHoldsTheSlots", "Renew_AfterAnotherHolderTookTheSlots_ReturnsFalse", "Release_OfALapsedGrant_DoesNotFreeASuccessorsSlots"]),
		(LeaseStoreFault.IgnoresACancelledToken, ["TryAcquire_WithACancelledToken_ThrowsAndTakesNothing"]),
		(LeaseStoreFault.AcceptsANullClaim, ["TryAcquire_WithANullClaim_ThrowsArgumentNull"]),
		(LeaseStoreFault.AcceptsAnInvalidClaim, ["TryAcquire_WithAnInvalidClaim_ThrowsArgumentExceptionAndTakesNothing"]),
		(LeaseStoreFault.RenewsAlwaysTrue, [RENEW_EXTENDS, "Renew_AfterTheTtlRanOut_ReturnsFalseEvenIfNobodyElseHoldsTheSlots", "Renew_AfterAnotherHolderTookTheSlots_ReturnsFalse", "Renew_ForAReleasedGrant_ReturnsFalse"]),
		(LeaseStoreFault.ReleaseDoesNothing, ["Release_FreesTheSlots"]),
		(LeaseStoreFault.ReleaseFreesTheKey, ["Release_Twice_FreesOnce", "Release_OfALapsedGrant_DoesNotFreeASuccessorsSlots"]),
		(LeaseStoreFault.AcceptsANullGrant, ["Renew_WithANullGrant_ThrowsArgumentNull", "Release_WithANullGrant_ThrowsArgumentNull"]),
		(LeaseStoreFault.OverGrantsUnderContention, ["TryAcquire_ConcurrentClaims_NeverTakeMoreThanTheCapacity"]),
		(LeaseStoreFault.FenceStartsAtZero, ["TryAcquire_OnAFreeKey_GrantsTheClaimedSlotsAndTtl", "TryAcquire_EveryGrantOfAKey_GetsAGreaterFenceThanTheOneBefore"]),
		(LeaseStoreFault.IgnoresTheKeySuffix, ["TryAcquire_WithAProtocolQualifiedKey_IsIndependentOfTheBareIdentity"]),
		(LeaseStoreFault.RefusesLongKeys, ["TryAcquire_WithA512CharacterKey_IsAccepted"]),
		(LeaseStoreFault.CutsKeys, ["TryAcquire_WithTwoKeysSharingAPrefix_DoNotInterfere"]),
	];

	/// <summary>Gets, for each fault, the scenarios that the suite must fail for a store that has it.</summary>
	/// <returns>The fault and the names of the scenarios.</returns>
	public static TheoryData<string, string[]> Failures()
	{
		TheoryData<string, string[]> data = [];
		foreach ((LeaseStoreFault fault, string[] scenarios) in _failures)
		{
			data.Add(fault.ToString(), scenarios);
		}

		return data;
	}

	// A scenario that ends with anything but a pass has an exception here; null is a pass.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The test exists to record whatever a scenario throws for a broken store.")]
	private static async Task<Dictionary<string, Exception?>> RunAllAsync(Func<LeaseStoreContractHarness> create)
	{
		Dictionary<string, Exception?> outcomes = [];
		foreach (ContractScenario<ILeaseStoreContractHarness> scenario in LeaseStoreContractScenarios.All)
		{
			await using LeaseStoreContractHarness harness = create();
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

	#region Broken stores fail

	/// <summary>
	/// Verifies that a store that grants more slots than the capacity allows fails the suite, and that the failure names the scenario of the clause it breaks.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Scenario_OnAStoreThatGrantsBeyondItsCapacity_FailsAndNamesItself()
	{
		// Arrange
		await using LeaseStoreContractHarness harness = LeaseStoreContractHarness.Faulty(LeaseStoreFault.GrantsBeyondCapacity);

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => LeaseStoreContractScenarios.Find("TryAcquire_WithCapacityTwo_GrantsTwoAndRefusesTheThird").RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith("TryAcquire_WithCapacityTwo_GrantsTwoAndRefusesTheThird: ", violation.Message, StringComparison.Ordinal);
		Assert.Contains("granted slots that were not free", violation.Message, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that each broken store fails the scenarios of the clauses it breaks, and that every failure is a contract violation whose message starts with the name of its scenario.
	/// </summary>
	/// <param name="fault">The name of the fault that breaks the store.</param>
	/// <param name="scenarios">The scenarios that must fail.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Suite_OnABrokenStore_FailsTheScenariosOfTheBrokenClause_ByName(string fault, string[] scenarios)
	{
		ArgumentNullException.ThrowIfNull(scenarios);

		// Act
		Dictionary<string, Exception?> outcomes = await RunAllAsync(() => LeaseStoreContractHarness.Faulty(Enum.Parse<LeaseStoreFault>(fault)));

		// Assert
		foreach (string name in scenarios)
		{
			ContractViolationException violation = Assert.IsType<ContractViolationException>(outcomes[name]);
			Assert.StartsWith(name + ": ", violation.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that every scenario of the suite is the target of at least one broken store, that is, is named in the table of faults above, and so is checked to fail for a fault of its own clause (that fault fails the
	/// scenario by name, in the test above). The check is not "fails for some fault": a store that answers every claim busy fails every scenario that begins with a grant, whatever the scenario asserts.
	/// </summary>
	[Fact]
	public void EveryScenario_IsTargetedByABrokenStore()
	{
		// Arrange
		string[] all = [.. LeaseStoreContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];
		string[] targeted = [.. _failures.SelectMany(static entry => entry.Scenarios).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(all, targeted);
	}

	/// <summary>
	/// Verifies that the table of faults names every fault, so that a fault that is added to the enum and not to the table is noticed: the faults of the table are all the faults but <see cref="LeaseStoreFault.None"/>, once each.
	/// </summary>
	[Fact]
	public void EveryFault_HasAnEntryInTheTableOfFailures()
	{
		// Arrange
		LeaseStoreFault[] expected = [.. Enum.GetValues<LeaseStoreFault>().Where(static fault => fault != LeaseStoreFault.None).Order()];

		// Act
		LeaseStoreFault[] tabled = [.. _failures.Select(static entry => entry.Fault).Order()];

		// Assert
		Assert.Equal(expected, tabled);
	}

	/// <summary>
	/// Verifies the control of the tests above: the same store without a fault passes every scenario, and none is reported as not applicable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Suite_OnAStoreWithoutAFault_PassesEveryScenario()
	{
		// Act
		Dictionary<string, Exception?> outcomes = await RunAllAsync(() => LeaseStoreContractHarness.Faulty(LeaseStoreFault.None));

		// Assert
		Assert.Equal(LeaseStoreContractScenarios.All.Count, outcomes.Count);
		Assert.All(outcomes, static outcome => Assert.True(outcome.Value is null, $"{outcome.Key}: {outcome.Value}"));
	}

	#endregion

	#region Not applicable

	/// <summary>
	/// Verifies that a harness that says its store does not expire grants in real time, and does not supply a clock the scenarios can advance, gets the scenarios that let a grant lapse reported as not applicable and not
	/// as a hang or a pass.
	/// </summary>
	/// <param name="scenario">The scenario that needs the clock.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(TTL_RAN_OUT)]
	[InlineData(RENEW_EXTENDS)]
	[InlineData("Renew_AfterTheTtlRanOut_ReturnsFalseEvenIfNobodyElseHoldsTheSlots")]
	[InlineData("Renew_AfterAnotherHolderTookTheSlots_ReturnsFalse")]
	[InlineData("Release_OfALapsedGrant_DoesNotFreeASuccessorsSlots")]
	public async Task Scenario_ThatNeedsAClockTheHarnessCannotAdvance_IsNotApplicable(string scenario)
	{
		// Arrange
		await using LeaseStoreContractHarness harness = new(new SimpleLeaseStore(TimeProvider.System), TimeProvider.System, LeaseStoreContractHarness.SimpleCapabilities(realTime: false));

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => LeaseStoreContractScenarios.Find(scenario).RunAsync(harness, Ct));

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
		foreach (ContractScenario<ILeaseStoreContractHarness> scenario in LeaseStoreContractScenarios.All)
		{
			Assert.Same(scenario, LeaseStoreContractScenarios.Find(scenario.Name));
		}

		_ = Assert.Throws<ArgumentException>(static () => LeaseStoreContractScenarios.Find("No_Such_Scenario"));
		_ = Assert.Throws<ArgumentException>(static () => LeaseStoreContractScenarios.Find(" "));
		_ = Assert.Throws<ArgumentNullException>(static () => LeaseStoreContractScenarios.Find(null!));
	}

	/// <summary>
	/// Verifies that a harness that states nothing is taken for a store that is shared with other processes and expires its grants on the real clock.
	/// </summary>
	[Fact]
	public void Capabilities_ByDefault_DescribeASharedStoreOnTheRealClock()
	{
		// Act
		LeaseStoreContractCapabilities capabilities = new();

		// Assert
		Assert.True(capabilities.IsSharedAcrossProcesses);
		Assert.True(capabilities.ExpiresInRealTime);
	}

	#endregion
}
