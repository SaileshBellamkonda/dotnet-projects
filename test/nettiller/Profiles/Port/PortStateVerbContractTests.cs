// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

using static GoldBull.NetTiller.Profiles.Port.PortProfileSamples;

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// The feature-verb contract, run against the pair of verbs that this package adds to the drivers scope: <see cref="PortStateExtensions.AddPortStateProfile"/> and <see cref="PortStateExtensions.UpdatePortStateProfile"/>.
/// </summary>
/// <remarks>
/// <para>
/// The pair has no <c>Remove</c> verb: a profile goes with its platform (see <c>RemoveDriver</c>), so only the scenarios of <c>Add</c>, <c>Update</c> and the container verb on a keyed builder apply.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateVerbContractTests
{
	private const string ADD_TWICE = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string UPDATE_ABSENT = "Update_OfAnAbsentItem_RecordsAProblem";

	private const string KEYED = "ContainerVerb_FromAKeyedBuilder_RecordsInformation";

	private const string KEY_PREFIX = "extension.";

	private const string KEY_SUFFIX = ".port-state";

	/// <summary>Gets the scenarios that apply to the pair, as theory data.</summary>
	public static TheoryData<string> Scenarios { get; } = [ADD_TWICE, UPDATE_ABSENT, KEYED];

	/// <summary>
	/// Verifies that the verbs of the pair keep the contract of the scenario.
	/// </summary>
	/// <param name="scenario">The name of the scenario of the contract.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public Task Scenario_OnThePortStateProfileVerbs_Passes(string scenario) =>
		FeatureVerbContractScenarios.Find(scenario).RunAsync(new ProfileHarness(), TestContext.Current.CancellationToken);

	private sealed class ProfileHarness : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new FeatureVerbSet
			{
				Seam = FeatureSeams.PLATFORM_DATA,
				Scope = FeatureScope.Container,
				Keys = [KEY_PREFIX + "cisco_asa" + KEY_SUFFIX, KEY_PREFIX + "cisco_nxos" + KEY_SUFFIX],
				Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddPortStateProfile(PlatformOf(key), Valid())),
				Update = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.UpdatePortStateProfile(PlatformOf(key), Valid())),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		private static string PlatformOf(string key) => key[KEY_PREFIX.Length..^KEY_SUFFIX.Length];
	}
}
