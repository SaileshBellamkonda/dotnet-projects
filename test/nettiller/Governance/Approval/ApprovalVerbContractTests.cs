// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// The feature-verb contract, run against the two verbs of the package, which are two verb sets of the governance seam of the whole container: the verb that adds the callback approval and the verb that removes it.
/// </summary>
/// <remarks>
/// <para>
/// The two verbs are two sets because the contract hands each set two keys and the verbs have one item whatever the key: a set that holds both would call the removal with the second key and look for findings about that key, while the removal
/// records them under the one key of the approval. The scenarios that are run are, for the addition, the same call twice, a container verb that is called from a keyed builder and the owner that every record and finding carries, and, for the
/// removal, the removal of an item that is not there and the owner. Two scenarios are not run: the removal of an item that is in force (it removes the first of two items and checks that the second stays in force) and the order in which two items
/// are in force. Both need two different items, the verbs have one item whatever the key, and the sets supply no probe of what an item owns (<c>Owns</c>), so the part of the first about dropping what the item registered could not be observed
/// either; the verb tests pin the removal of the item in force instead. The scenarios for verbs that the sets do not have (the same item through a second overload of the addition, an update, the selection of an exclusive seam) are left out
/// by the filter of the contract, because the sets define none of those verbs. The sets supply no <c>Owns</c> because none of the scenarios that are run reads it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalVerbContractTests
{
	private const string ADD_TWICE = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string REMOVE_ABSENT = "Remove_OfAnAbsentItem_RecordsInformationNotAProblem";

	private const string KEYED_BUILDER = "ContainerVerb_FromAKeyedBuilder_RecordsInformation";

	private const string OWNER = "Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding";

	private const string PACKAGE = "GoldBull.NetTiller.Governance.Approval";

	private static readonly ApprovalCallback _callback = static (_, _) => ValueTask.FromResult<ApprovalDecision?>(null);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that adding the approval twice changes nothing the second time.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TheApprovalTwice_ChangesNothingTheSecondTime() => FeatureVerbContractScenarios.Find(ADD_TWICE).RunAsync(new ApprovalHarness(adds: true), Ct);

	/// <summary>
	/// Verifies that adding the approval from a keyed builder records information that the verb belongs to the whole container.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_FromAKeyedBuilder_RecordsInformation() => FeatureVerbContractScenarios.Find(KEYED_BUILDER).RunAsync(new ApprovalHarness(adds: true), Ct);

	/// <summary>
	/// Verifies that every record and finding of the verb that adds the approval carries the owner the set names, the full name of the assembly of the package.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_RecordsTheNameOfTheAssemblyAsOwnerOnEveryRecordAndFinding() => FeatureVerbContractScenarios.Find(OWNER).RunAsync(new ApprovalHarness(adds: true), Ct);

	/// <summary>
	/// Verifies that removing an approval that is not there records information, never a problem, and leaves nothing in force.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_OfAnApprovalThatIsNotThere_RecordsInformationNotAProblem() => FeatureVerbContractScenarios.Find(REMOVE_ABSENT).RunAsync(new ApprovalHarness(adds: false), Ct);

	/// <summary>
	/// Verifies that every finding of the verb that removes the approval carries the owner the set names, the full name of the assembly of the package.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_RecordsTheNameOfTheAssemblyAsOwnerOnEveryFinding() => FeatureVerbContractScenarios.Find(OWNER).RunAsync(new ApprovalHarness(adds: false), Ct);

	private sealed class ApprovalHarness(bool adds) : IFeatureVerbContractHarness
	{
		// The verbs have one item whatever the key: the lambdas ignore the key, so a scenario that uses the second key calls the same verb again and finds the item that was recorded, and every check about the second key is vacuous
		// (the checks about the first key, which are the ones that can fail, are not).
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = adds
			?
			[
				new()
				{
					Seam = FeatureSeams.GOVERNANCE,
					Scope = FeatureScope.Container,
					Keys = ["callback-approval", "callback-approval-unused"],
					Owner = PACKAGE,
					Add = static (builder, key) => _ = builder.ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback)),
				},
			]
			:
			[
				new()
				{
					Seam = FeatureSeams.GOVERNANCE,
					Scope = FeatureScope.Container,
					Keys = ["callback-approval", "callback-approval-unused"],
					Owner = PACKAGE,
					Remove = static (builder, key) => _ = builder.ConfigureGovernance(static governance => governance.RemoveCallbackApproval()),
				},
			];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}
	}
}
