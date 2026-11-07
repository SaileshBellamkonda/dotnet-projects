// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// The feature-verb contract, run against the two verbs of the package, which are two verb sets of the governance seam of the whole container: the verb that adds the hash-chained audit and the verb that removes it.
/// </summary>
/// <remarks>
/// <para>
/// The two verbs are two sets because the contract hands each set two keys and the verbs have one item whatever the key: a set that holds both would call the removal with the second key and look for findings about that key, while the removal
/// records them under the one key of the audit. The scenarios that are run are, for the addition, the same call twice, a container verb that is called from a keyed builder and the owner that every record and finding carries, and, for the
/// removal, the removal of an item that is not there and the owner. Two scenarios are not run: the removal of an item that is in force (it removes the first of two items and checks that the second stays in force) and the order in which two items
/// are in force. Both need two different items, the verbs have one item whatever the key, so the verb tests pin the removal of the item in force instead (it takes out exactly what the addition registered). The sets supply the probe of what the
/// item owns (<c>Owns</c>: the sink contract is registered), and the addition set lists the overload that hands over a head as the other route, so the scenario about the same item through the other overload is run too. The scenarios for verbs that the sets do not have (an update, the selection of an exclusive seam) are left out
/// by the filter of the contract, because the sets define none of those verbs.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditChainVerbContractTests
{
	private const string ADD_TWICE = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string REMOVE_ABSENT = "Remove_OfAnAbsentItem_RecordsInformationNotAProblem";

	private const string OTHER_OVERLOAD = "Add_TheSameItemThroughItsOtherOverload_ChangesNothing";

	private const string KEYED_BUILDER = "ContainerVerb_FromAKeyedBuilder_RecordsInformation";

	private const string OWNER = "Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding";

	private const string PACKAGE = "GoldBull.NetTiller.Governance.AuditChain";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// One method for both overloads: the same destination is what makes a second call a call that changes nothing (another destination is a problem).
	private static MemoryStream NewDestination() => new();

	/// <summary>
	/// Verifies that adding the audit twice changes nothing the second time.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TheAuditTwice_ChangesNothingTheSecondTime() => FeatureVerbContractScenarios.Find(ADD_TWICE).RunAsync(new AuditChainHarness(adds: true), Ct);

	/// <summary>
	/// Verifies that the audit is the same item whichever overload of the verb added it (with a head or without), in either order: nothing that is in force changes and no registration or record is added by the second route.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TheAuditThroughItsOtherOverload_ChangesNothing() => FeatureVerbContractScenarios.Find(OTHER_OVERLOAD).RunAsync(new AuditChainHarness(adds: true), Ct);

	/// <summary>
	/// Verifies that adding the audit from a keyed builder records information that the verb belongs to the whole container.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_FromAKeyedBuilder_RecordsInformation() => FeatureVerbContractScenarios.Find(KEYED_BUILDER).RunAsync(new AuditChainHarness(adds: true), Ct);

	/// <summary>
	/// Verifies that every record and finding of the verb that adds the audit carries the owner the set names, the full name of the assembly of the package.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_RecordsTheNameOfTheAssemblyAsOwnerOnEveryRecordAndFinding() => FeatureVerbContractScenarios.Find(OWNER).RunAsync(new AuditChainHarness(adds: true), Ct);

	/// <summary>
	/// Verifies that removing an audit that is not there records information, never a problem, and leaves nothing in force.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_OfAnAuditThatIsNotThere_RecordsInformationNotAProblem() => FeatureVerbContractScenarios.Find(REMOVE_ABSENT).RunAsync(new AuditChainHarness(adds: false), Ct);

	/// <summary>
	/// Verifies that every finding of the verb that removes the audit carries the owner the set names, the full name of the assembly of the package.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_RecordsTheNameOfTheAssemblyAsOwnerOnEveryFinding() => FeatureVerbContractScenarios.Find(OWNER).RunAsync(new AuditChainHarness(adds: false), Ct);

	private sealed class AuditChainHarness(bool adds) : IFeatureVerbContractHarness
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
					Keys = ["hash-chained-audit", "hash-chained-audit-unused"],
					Owner = PACKAGE,
					Add = static (builder, key) => _ = builder.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination)),
					AddOverload = static (builder, key) => _ = builder.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination, AuditChainHead.Genesis)),
					Owns = static (services, key, domain) => services.Any(static descriptor => descriptor.ServiceType == typeof(IAuditSink)),
				},
			]
			:
			[
				new()
				{
					Seam = FeatureSeams.GOVERNANCE,
					Scope = FeatureScope.Container,
					Keys = ["hash-chained-audit", "hash-chained-audit-unused"],
					Owner = PACKAGE,
					Remove = static (builder, key) => _ = builder.ConfigureGovernance(static governance => governance.RemoveHashChainedAudit()),
					Owns = static (services, key, domain) => services.Any(static descriptor => descriptor.ServiceType == typeof(IAuditSink)),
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
