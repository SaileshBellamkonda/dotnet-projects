// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Guards;

/// <summary>
/// Guards for the contract suite of the structured output parser: every scenario has its test in the xunit adapter and the other way round, as for the other suites of <c>NetTiller.TestKit</c>
/// (see <see cref="ContractSuiteGuardTests"/>, which also keeps the scenario files free of any test framework and of reflection).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredParserContractGuardTests
{
	/// <summary>
	/// Verifies that the adapter of the structured output parser contract has one test for each scenario, named like it, and no other test.
	/// </summary>
	[Fact]
	public void StructuredParserAdapter_HasExactlyOneTestPerScenario()
	{
		// Arrange
		string[] scenarios = [.. StructuredOutputParserContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] tests =
		[
			.. typeof(StructuredOutputParserContractTests).GetMethods()
				.Where(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
				.Select(static method => method.Name)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(scenarios, tests);
	}

	/// <summary>
	/// Verifies that the scenario names are unique and that every scenario states the clause it checks in a sentence.
	/// </summary>
	[Fact]
	public void StructuredParserScenarios_HaveUniqueNames_AndStateTheirClause()
	{
		// Arrange
		string[] names = [.. StructuredOutputParserContractScenarios.All.Select(static scenario => scenario.Name)];

		// Assert
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(StructuredOutputParserContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}
}
