// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The feature-verb contract, run against the verb that adds the policy engine, an item of the governance seam of the whole container.
/// </summary>
/// <remarks>
/// <para>
/// The verb adds one item, the engine, so the scenarios that ask for a second item do not apply and are not run: the removal of an item in force while another stays (a second item does not exist) is covered by the tests of the verbs
/// instead, which compare the service collection before the engine was added with the one after it was removed. The scenarios that do apply are the same call twice, the container verb that is called from a keyed builder and the owner that every
/// record and finding carries, run on the verb that adds the engine alone (the scenarios that name the second key look for findings about that key, and the verbs of this package have one fixed key), and the removal and the update of an absent engine,
/// run on the set that lists those verbs.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyEngineVerbContractTests
{
	private const string ADD_TWICE = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string REMOVE_ABSENT = "Remove_OfAnAbsentItem_RecordsInformationNotAProblem";

	private const string UPDATE_ABSENT = "Update_OfAnAbsentItem_RecordsAProblem";

	private const string KEYED_BUILDER = "ContainerVerb_FromAKeyedBuilder_RecordsInformation";

	private const string OWNER = "Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that adding the engine twice changes nothing the second time.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_TheEngineTwice_ChangesNothingTheSecondTime() => FeatureVerbContractScenarios.Find(ADD_TWICE).RunAsync(new PolicyEngineHarness(), Ct);

	/// <summary>
	/// Verifies that removing an engine that was never added is information and not a problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Remove_OfAnAbsentEngine_RecordsInformationNotAProblem() => FeatureVerbContractScenarios.Find(REMOVE_ABSENT).RunAsync(new PolicyEngineHarness(withRemoveAndUpdate: true), Ct);

	/// <summary>
	/// Verifies that updating an engine that was never added is a problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Update_OfAnAbsentEngine_RecordsAProblem() => FeatureVerbContractScenarios.Find(UPDATE_ABSENT).RunAsync(new PolicyEngineHarness(withRemoveAndUpdate: true), Ct);

	/// <summary>
	/// Verifies that adding the engine from a keyed builder records information that the verb belongs to the whole container.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_FromAKeyedBuilder_RecordsInformation() => FeatureVerbContractScenarios.Find(KEYED_BUILDER).RunAsync(new PolicyEngineHarness(), Ct);

	/// <summary>
	/// Verifies that every record and finding of the verb carries the owner the set names, the full name of the assembly of the package.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Add_RecordsTheNameOfTheAssemblyAsOwnerOnEveryRecordAndFinding() => FeatureVerbContractScenarios.Find(OWNER).RunAsync(new PolicyEngineHarness(), Ct);

	private sealed class PolicyEngineHarness(bool withRemoveAndUpdate = false) : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets =>
		[
			new()
			{
				// The verb adds one item, the engine, and its lambda ignores the key: a scenario that adds the second key calls the same verb again and finds the engine, so every check about the second key is vacuous here
				// (the checks about the first key, which are the ones that can fail, are not). The set that lists Remove and Update is for the scenarios about an absent engine only: the scenarios that update or remove
				// the second key look for findings about that key, which a verb with one fixed key cannot give.
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Keys = ["policy-engine", "policy-engine-unused"],
				Owner = "GoldBull.NetTiller.Governance.PolicyEngine",
				Add = static (builder, key) => _ = builder.ConfigureGovernance(static governance => governance.AddPolicyEngine()),
				Remove = withRemoveAndUpdate ? static (builder, key) => _ = builder.ConfigureGovernance(static governance => governance.RemovePolicyEngine()) : null,
				Update = withRemoveAndUpdate ? static (builder, key) => _ = builder.ConfigureGovernance(static governance => governance.UpdatePolicyEngine(static _ => { })) : null,
				Owns = static (services, key, domain) => services.Any(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<PolicyEngineOptions>)),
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
