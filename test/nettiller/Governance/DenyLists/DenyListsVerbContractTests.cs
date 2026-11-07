// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The feature-verb contract, run against the verbs of the package, which are one verb set of the platform-data seam of the whole container: the verb that adds the list of a device type, the verb that replaces it and the verb that removes it, all for the
/// keys that the core records for an extension of a platform (<c>extension.&lt;platform&gt;.dangerous-commands</c>).
/// </summary>
/// <remarks>
/// <para>
/// The set shares its keys between the three verbs, which are real keys of the registry, so the scenarios that add an item and then remove or update the same item run: the same item twice, the item that is not there (removed: information; replaced: a
/// problem), a container verb called from a keyed builder, the order of two items, the removal of an item that is in force, and the owner that every record and finding carries. The scenario about the second route of the addition is not run: the second
/// route of the addition of a list is the verb that adds the lists of the library, which records the list of every other platform too, so it is not the same item through another overload.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DenyListsVerbContractTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Governance.DenyLists";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the names of the scenarios of the contract that apply to the set.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios =>
	[
		"Add_TheSameItemTwice_ChangesNothingTheSecondTime",
		"Remove_OfAnAbsentItem_RecordsInformationNotAProblem",
		"Update_OfAnAbsentItem_RecordsAProblem",
		"ContainerVerb_FromAKeyedBuilder_RecordsInformation",
		"Add_TwoItems_AreInForceInTheOrderTheyWereAdded",
		"Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers",
		"Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding",
	];

	/// <summary>
	/// Verifies that the verbs of the package keep the feature-verb contract, scenario by scenario.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public Task Verbs_KeepTheFeatureVerbContract(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(new DenyListsHarness(), Ct);

	private sealed class DenyListsHarness : IFeatureVerbContractHarness
	{
		// The three verbs are called with the key that the core records for the extension, so the platform of the call is cut from it; the key is the one of a real platform of the registry. The list is the same for every key: the equal list is what makes a second call a
		// call that changes nothing.
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.PLATFORM_DATA,
				Scope = FeatureScope.Container,
				Keys = ["extension.cisco_ios.dangerous-commands", "extension.linux.dangerous-commands"],
				Owner = PACKAGE,
				Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddDangerousCommandLists(PlatformOf(key), ListOf())),
				Update = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.UpdateDangerousCommandLists(PlatformOf(key), ListOf())),
				Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemoveDangerousCommandLists(PlatformOf(key))),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		private static string PlatformOf(string key) => key.Split('.')[1];

		private static DangerousCommandList ListOf() => new() { Commands = ["reload", "write erase"] };
	}
}
