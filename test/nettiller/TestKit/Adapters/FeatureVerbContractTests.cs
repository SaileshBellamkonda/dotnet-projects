// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="FeatureVerbContractScenarios"/>: derive a test class in the test project of a package, supply the harness with the verb sets of its seams, and every scenario of the feature-verb contract
/// runs against those verbs as a test of the same name.
/// </summary>
/// <remarks>
/// <para>
/// There is one test per scenario and its method name is the name of the scenario, so a test result names the clause that failed. A scenario is applied to every verb set of the harness that it fits; it is reported as
/// skipped, with the reason, only when no set fits, for example when the package supplies no <c>Remove</c> verb. A test of the derived class that is skipped for another reason is a defect of the harness.
/// </para>
/// <para>
/// The derived class creates a new harness for each test (<see cref="CreateHarness"/>) and owns nothing across tests. The scenarios build service collections of their own and do not share state, so the derived class may run in
/// parallel.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class FeatureVerbContractTests
{
	/// <summary>Creates the harness of the package under test for one scenario.</summary>
	/// <returns>The harness.</returns>
	protected abstract IFeatureVerbContractHarness CreateHarness();

	/// <summary>Selecting a second item on an exclusive seam replaces the first: only the new selection is in force, the history keeps both selections, and the second is recorded as selected or replaced; when the set supplies a probe of what an item owns, the first selection owns nothing any more and the second owns something.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned() => RunAsync(nameof(Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned));

	/// <summary>Adding an item that the same package added to the same builder before changes nothing that is in force, adds no registration and no record to the history, and is not a problem.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TheSameItemTwice_ChangesNothingTheSecondTime() => RunAsync(nameof(Add_TheSameItemTwice_ChangesNothingTheSecondTime));

	/// <summary>Removing an item that was never added leaves nothing in force and is reported as information, not as a problem.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_OfAnAbsentItem_RecordsInformationNotAProblem() => RunAsync(nameof(Remove_OfAnAbsentItem_RecordsInformationNotAProblem));

	/// <summary>Updating an item that was never added puts nothing in force and is reported as a problem, because a verb the host called must not do nothing without saying so.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Update_OfAnAbsentItem_RecordsAProblem() => RunAsync(nameof(Update_OfAnAbsentItem_RecordsAProblem));

	/// <summary>A selection in one credential domain does not displace the selection of another domain, and a second selection in a domain replaces only that domain's first, with the registrations it owned when the set supplies a probe of what an item owns.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone() => RunAsync(nameof(Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone));

	/// <summary>A verb of the whole container that is called from the builder of a credential domain is reported as information, and its effect is in force in every domain.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task ContainerVerb_FromAKeyedBuilder_RecordsInformation() => RunAsync(nameof(ContainerVerb_FromAKeyedBuilder_RecordsInformation));

	private async Task RunAsync(string name)
	{
		ContractScenario<IFeatureVerbContractHarness> scenario = FeatureVerbContractScenarios.Find(name);
		IFeatureVerbContractHarness harness = CreateHarness();

		try
		{
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
