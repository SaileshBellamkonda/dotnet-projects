// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;
using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Guards;

/// <summary>
/// Guards for the contract suites of <c>NetTiller.TestKit</c>: every scenario has its test in the xunit adapter and the other way round, and the scenario sets stay free of any test
/// framework and of reflection so that the testing package can take them over.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContractSuiteGuardTests
{
	/// <summary>
	/// Verifies that the adapter of the transport contract has one test for each scenario, named like it, and no other test.
	/// </summary>
	[Fact]
	public void TransportAdapter_HasExactlyOneTestPerScenario()
	{
		// Act / Assert
		AssertAdapterMatchesScenarios(typeof(TransportContractTests), [.. TransportContractScenarios.All.Select(static scenario => scenario.Name)]);
	}

	/// <summary>
	/// Verifies that the adapter of the SSH channel provider contract has one test for each scenario, named like it, and no other test.
	/// </summary>
	[Fact]
	public void SshChannelProviderAdapter_HasExactlyOneTestPerScenario()
	{
		// Act / Assert
		AssertAdapterMatchesScenarios(typeof(SshChannelProviderContractTests), [.. SshChannelProviderContractScenarios.All.Select(static scenario => scenario.Name)]);
	}

	/// <summary>
	/// Verifies that the adapter of the capability provider contract has one test for each scenario, named like it, and no other test.
	/// </summary>
	[Fact]
	public void CapabilityProviderAdapter_HasExactlyOneTestPerScenario()
	{
		// Act / Assert
		AssertAdapterMatchesScenarios(typeof(DeviceCapabilityProviderContractTests<>), [.. DeviceCapabilityProviderContractScenarios.All<ISshChannelProvider>().Select(static scenario => scenario.Name)]);
	}

	/// <summary>
	/// Verifies that the adapter of the driver contract has one test for each scenario, named like it, and no other test.
	/// </summary>
	[Fact]
	public void DriverAdapter_HasExactlyOneTestPerScenario()
	{
		// Act / Assert
		AssertAdapterMatchesScenarios(typeof(DriverContractTests), [.. DriverContractScenarios.All.Select(static scenario => scenario.Name)]);
	}

	/// <summary>
	/// Verifies that the scenario names are unique within a set and that every scenario states the clause it checks.
	/// </summary>
	[Fact]
	public void Scenarios_HaveUniqueNames_AndStateTheirClause()
	{
		// Arrange
		string[] names = [.. TransportContractScenarios.All.Select(static scenario => scenario.Name)];
		string[] channelNames = [.. SshChannelProviderContractScenarios.All.Select(static scenario => scenario.Name)];
		string[] capabilityNames = [.. DeviceCapabilityProviderContractScenarios.All<ISshChannelProvider>().Select(static scenario => scenario.Name)];
		string[] driverNames = [.. DriverContractScenarios.All.Select(static scenario => scenario.Name)];
		string[] clauses =
		[
			.. TransportContractScenarios.All.Select(static scenario => scenario.Clause),
			.. SshChannelProviderContractScenarios.All.Select(static scenario => scenario.Clause),
			.. DeviceCapabilityProviderContractScenarios.All<ISshChannelProvider>().Select(static scenario => scenario.Clause),
			.. DriverContractScenarios.All.Select(static scenario => scenario.Clause),
		];

		// Assert
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(channelNames.Length, channelNames.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(capabilityNames.Length, capabilityNames.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(driverNames.Length, driverNames.Distinct(StringComparer.Ordinal).Count());
		Assert.All(clauses, static clause => Assert.True(clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that the scenario sets and their harness interfaces use neither a test framework nor reflection, both the ones that the testing package ships to consumers who use any framework (the folder
	/// <c>src/nettiller/Testing/Contracts</c>, where trimming and native AOT must not be affected either) and the ones that stay in the test kit. Only the adapter folder may name xunit.
	/// </summary>
	[Fact]
	public void ScenarioSets_UseNoTestFramework_AndNoReflection()
	{
		// Arrange
		string keptFolder = Path.Combine(ContractSources.TestKitDirectory, "Contracts");
		string shippedFolder = Path.GetFullPath(Path.Combine(ContractSources.ProductDirectory, "..", "Testing", "Contracts"));
		string[] keptFiles = [.. Directory.EnumerateFiles(keptFolder, "*.cs")];
		string[] shippedFiles = [.. Directory.EnumerateFiles(shippedFolder, "*.cs")];
		string[] files = [.. keptFiles, .. shippedFiles];
		Regex frameworks = new(@"\bXunit\b|\[Fact|\[Theory|Assert\.", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
		Regex reflection = new(@"System\.Reflection|Activator\.|MakeGenericType|\.GetMethods?\(|\.GetProperties?\(|\.GetFields?\(|Assembly\.", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

		// Act
		string[] withFramework = [.. files.Where(file => frameworks.IsMatch(File.ReadAllText(file))).Select(static file => Path.GetFileName(file))];
		string[] withReflection = [.. files.Where(file => reflection.IsMatch(File.ReadAllText(file))).Select(static file => Path.GetFileName(file))];

		// Assert
		Assert.NotEmpty(keptFiles);
		Assert.NotEmpty(shippedFiles);
		Assert.Empty(withFramework);
		Assert.Empty(withReflection);
	}

	private static void AssertAdapterMatchesScenarios(Type adapter, string[] scenarioNames)
	{
		// The tests are the public methods that carry a [Fact]; their names must be the names of the scenarios.
		string[] tests =
		[
			.. adapter.GetMethods()
				.Where(static method => method.GetCustomAttributes(typeof(FactAttribute), inherit: false).Length > 0)
				.Select(static method => method.Name)
				.Order(StringComparer.Ordinal),
		];

		Assert.Equal([.. scenarioNames.Order(StringComparer.Ordinal)], tests);
	}
}
