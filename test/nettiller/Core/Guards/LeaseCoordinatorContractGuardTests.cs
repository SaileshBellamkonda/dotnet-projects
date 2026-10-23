// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Guards;

/// <summary>
/// Guards for the contract suite of the lease coordinator: every scenario has its test in the xunit adapter and the other way round, as for the other suites of <c>NetTiller.TestKit</c>
/// (see <see cref="ContractSuiteGuardTests"/>, which also keeps the scenario files free of any test framework and of reflection).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LeaseCoordinatorContractGuardTests
{
	/// <summary>
	/// Verifies that the adapter of the lease coordinator contract has one test for each scenario, named like it, and no other test.
	/// </summary>
	[Fact]
	public void LeaseCoordinatorAdapter_HasExactlyOneTestPerScenario()
	{
		// Arrange
		string[] scenarios = [.. LeaseCoordinatorContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] tests =
		[
			.. typeof(LeaseCoordinatorContractTests).GetMethods()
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
	public void LeaseCoordinatorScenarios_HaveUniqueNames_AndStateTheirClause()
	{
		// Arrange
		string[] names = [.. LeaseCoordinatorContractScenarios.All.Select(static scenario => scenario.Name)];

		// Assert
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(LeaseCoordinatorContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}
}
