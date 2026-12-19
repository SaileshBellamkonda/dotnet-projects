// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Guards;

/// <summary>
/// Guards for the contract suite of the connection guard: every scenario has its test in the xunit adapter and the other way round, each test has a time limit, and the catalog of scenarios is pinned, as for the other suites
/// of <c>NetTiller.TestKit</c> (see <see cref="ContractSuiteGuardTests"/>, which also keeps the scenario files free of any test framework and of reflection).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionGuardContractGuardTests
{
	// The catalog, in the order of the contract: decisions, refusals, what the guard is told, the file channel, concurrency. A scenario that is added, renamed or removed changes this list on purpose.
	private static readonly string[] _catalog =
	[
		"Evaluate_ForADeviceWithoutHistory_AllowsTheFirstAttempt",
		"Evaluate_WithTheConnectRetry_IsAskedOnceForEveryAttempt",
		"Evaluate_WhenDrivenToRefuse_RefusesTheCallBeforeAnythingIsOpened",
		"Evaluate_WhenItRefuses_NamesItsOwnReasonCodeAndTheKindItDeclares",
		"Evaluate_ForTwoDevices_JudgesEachOnItsOwn",
		"Evaluate_ForAnEndpointAttempt_AllowsItAndLearnsHowItEnded",
		"Evaluate_AfterTheCommandLineIsRefused_AllowsAnotherProtocolOfTheDevice",
		"Observe_AfterEveryAttempt_IsToldHowItEnded",
		"Observe_WhenTheGuardFailsToLearn_DoesNotChangeTheResultOfTheAttempt",
		"Observe_WhenALaterGuardRefuses_IsToldNotAttemptedAndGivesBackWhatItHeld",
		"Observe_WhenTheCallerCancelsWhileALaterGuardDecides_IsToldCancelledAndGivesBackWhatItHeld",
		"Observe_WhenTheCallerCancelsWhileConnecting_IsToldCancelledAndGivesBackWhatItHeld",
		"Evaluate_WhenAGuardThrowsOrAnswersNothing_RefusesWithFixedText",
		"Evaluate_WhenALaterGuardNeverAnswers_RefusesAtTheBoundAndGivesBackWhatItHeld",
		"Evaluate_ForTheFileChannelOfATransfer_IsAskedAfterTheShell",
		"Evaluate_ForConcurrentAttemptsAtDifferentDevices_DecidesEachOnItsOwn",
	];

	/// <summary>
	/// Verifies that the adapter of the connection guard contract has one test for each scenario, named like it, and no other test.
	/// </summary>
	[Fact]
	public void ConnectionGuardAdapter_HasExactlyOneTestPerScenario()
	{
		// Arrange
		string[] scenarios = [.. ConnectionGuardContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] tests =
		[
			.. typeof(ConnectionGuardContractTests).GetMethods()
				.Where(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
				.Select(static method => method.Name)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.NotEmpty(scenarios);
		Assert.Equal(scenarios, tests);
	}

	/// <summary>
	/// Verifies that the scenario names are unique and that every scenario states the clause it checks in a sentence.
	/// </summary>
	[Fact]
	public void ConnectionGuardScenarios_HaveUniqueNames_AndStateTheirClause()
	{
		// Arrange
		string[] names = [.. ConnectionGuardContractScenarios.All.Select(static scenario => scenario.Name)];

		// Assert
		Assert.NotEmpty(names);
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(ConnectionGuardContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that every test of the adapter has a time limit: a scenario that makes calls on several threads is bounded only to stop a hang from being the failure, and the test must stop a hang that the bound misses.
	/// </summary>
	[Fact]
	public void ConnectionGuardAdapter_GivesEveryTestATimeLimit()
	{
		// Arrange
		FactAttribute[] attributes =
		[
			.. typeof(ConnectionGuardContractTests).GetMethods()
				.SelectMany(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: false).Cast<FactAttribute>()),
		];

		// Assert
		Assert.NotEmpty(attributes);
		Assert.All(attributes, static attribute => Assert.True(attribute.Timeout > 0, "A test of the adapter must carry a timeout."));
	}

	/// <summary>
	/// Verifies that the catalog of scenarios is the one the contract documents, in its order: adding, renaming or removing a scenario changes the contract that implementers are held to, so it is a deliberate change of this list.
	/// </summary>
	[Fact]
	public void ConnectionGuardScenarios_AreTheCatalogOfTheContract()
	{
		// Act
		string[] names = [.. ConnectionGuardContractScenarios.All.Select(static scenario => scenario.Name)];

		// Assert
		Assert.Equal(_catalog, names);
	}
}
