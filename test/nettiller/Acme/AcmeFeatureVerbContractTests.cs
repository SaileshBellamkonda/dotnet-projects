// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The feature-verb contract of NetTiller.TestKit, run on the verbs of the Acme package the way a package outside NetTiller runs it: derive from the adapter, supply the harness, and every scenario of the contract is a test of the
/// same name.
/// </summary>
/// <remarks>
/// <para>
/// The six scenarios of the adapter run on every set of the harness that they fit. The scenarios of the container seams and the scenario of the log block run by name, and none of them may be reported as not applicable: the harness of Acme lists
/// a set that fits each, so a scenario that fits no set is a defect of the harness and fails here.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AcmeFeatureVerbContractTests : FeatureVerbContractTests
{
	private static readonly string[] _packageSeamNames =
	[
		"LogBlock_OfAPackage_IsFreeAndHoldsTheEventIdsOfThePackage",
	];

	/// <summary>Gets the names of the scenarios of the container seams.</summary>
	/// <value>The names, in the order of the list.</value>
	public static TheoryData<string> ContainerSeamScenarios => [.. FeatureVerbContractScenarios.ContainerSeams.Select(static scenario => scenario.Name)];

	/// <summary>Gets the names of the scenarios of the package seams that fit Acme, written out so that a scenario that is missing from the list fails by its name.</summary>
	/// <value>The name of the log-block scenario.</value>
	public static TheoryData<string> PackageSeamScenarios => [.. _packageSeamNames];

	/// <inheritdoc/>
	protected override IFeatureVerbContractHarness CreateHarness() => new AcmeFeatureVerbHarness();

	/// <summary>
	/// Verifies that every scenario of the container seams passes on the verbs of Acme, and that none of them is not applicable to the harness.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(ContainerSeamScenarios))]
	public Task ContainerSeamScenario_OnTheVerbsOfAcme_Passes(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(CreateHarness(), TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that every scenario of the package seams passes on the verbs of Acme, and that none of them is not applicable to the harness.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(PackageSeamScenarios))]
	public Task PackageSeamScenario_OnTheVerbsOfAcme_Passes(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(CreateHarness(), TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that the names of the package seams are exactly the names that Acme runs, so a scenario added to the list without a test here fails.
	/// </summary>
	[Fact]
	public void PackageSeamScenarios_AreAllRunByAcme()
	{
		// Arrange
		string[] listed = [.. FeatureVerbContractScenarios.PackageSeams.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] run = [.. _packageSeamNames.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(listed, run);
	}
}
