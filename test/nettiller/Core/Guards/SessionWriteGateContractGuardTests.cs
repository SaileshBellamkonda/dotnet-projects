// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Guards;

/// <summary>
/// Guards for the contract suite of the session write gate: every scenario has its test in the xunit adapter and the other way round, each test has a time limit, and the catalog of scenarios is pinned, as for the other suites
/// of <c>NetTiller.TestKit</c> (see <see cref="ContractSuiteGuardTests"/>, which also keeps the scenario files free of any test framework and of reflection).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionWriteGateContractGuardTests
{
	// The catalog, in the order of the contract: what is allowed, what is denied, what follows a refusal, a configuration send, what the gate is told, a gate that fails, cancellation, concurrency. A scenario that is added,
	// renamed or removed changes this list on purpose.
	private static readonly string[] _catalog =
	[
		"Write_AllowedByTheGate_ReachesTheDeviceUnchanged",
		"Write_DeniedByTheGate_IsRefusedBeforeAnythingIsWritten",
		"Write_AfterARefusal_IsDecidedAsBefore",
		"SendConfig_WithADeniedLine_IsRefusedAsAWholeBeforeAnyLineIsWritten",
		"Gate_ForEachWrite_IsToldItsKindAndText",
		"Gate_ForAConfigSend_IsToldTheWholeListBeforeTheFirstLineIsWritten",
		"Gate_ForSeveralOperationIntents_DecidesThemTogether",
		"Gate_ForAnUpload_IsAskedOnceBeforeAnythingIsOpenedAndNeverAllowedWhileFailing",
		"Gate_WhenItFails_DeniesTheWriteWithAFixedText",
		"Gate_WhenItNeverAnswers_IsNotLetThroughAtTheBound",
		"Gate_WithACancelledToken_NeverAllowsADeniedWrite",
		"Gate_CalledFromSessionsAtOnce_DecidesEachCallOnItsOwn",
	];

	/// <summary>
	/// Verifies that the adapter of the session write gate contract has one test for each scenario, named like it, and no other test.
	/// </summary>
	[Fact]
	public void SessionWriteGateAdapter_HasExactlyOneTestPerScenario()
	{
		// Arrange
		string[] scenarios = [.. SessionWriteGateContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] tests =
		[
			.. typeof(SessionWriteGateContractTests).GetMethods()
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
	public void SessionWriteGateScenarios_HaveUniqueNames_AndStateTheirClause()
	{
		// Arrange
		string[] names = [.. SessionWriteGateContractScenarios.All.Select(static scenario => scenario.Name)];

		// Assert
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(SessionWriteGateContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that every test of the adapter has a time limit: a scenario drives sessions through the gate under test, and the bound inside the scenarios only turns a gate that hangs into a failure with a message, so the test must
	/// stop a hang that the bound misses.
	/// </summary>
	[Fact]
	public void SessionWriteGateAdapter_GivesEveryTestATimeLimit()
	{
		// Arrange
		FactAttribute[] attributes =
		[
			.. typeof(SessionWriteGateContractTests).GetMethods()
				.SelectMany(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: false).Cast<FactAttribute>()),
		];

		// Assert
		Assert.NotEmpty(attributes);
		Assert.All(attributes, static attribute => Assert.InRange(attribute.Timeout, 1, 300_000));
	}

	/// <summary>
	/// Verifies that the catalog of scenarios is the one the contract documents, in its order: adding, renaming or removing a scenario changes the contract that implementers are held to, so it is a deliberate change of this list.
	/// </summary>
	[Fact]
	public void SessionWriteGateScenarios_AreTheCatalogOfTheContract()
	{
		// Act
		string[] names = [.. SessionWriteGateContractScenarios.All.Select(static scenario => scenario.Name)];

		// Assert
		Assert.Equal(_catalog, names);
	}
}
