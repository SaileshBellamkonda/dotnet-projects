// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The feature-verb contract, run against every pair of verbs of the drivers scope: the drivers themselves and the aliases, file-transfer command sets, platform extensions and detection signatures that are attached to them.
/// </summary>
/// <remarks>
/// <para>
/// All these seams are of the whole container, so the scenarios of <c>Add</c>, <c>Remove</c> and <c>Update</c> and the one about a container verb on a keyed builder are run for each pair that supplies the verbs they need.
/// Each pair has a harness of its own, so a failure names the pair.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverFeatureVerbContractTests
{
	private const string ADD_TWICE = "Add_TheSameItemTwice_ChangesNothingTheSecondTime";

	private const string REMOVE_ABSENT = "Remove_OfAnAbsentItem_RecordsInformationNotAProblem";

	private const string UPDATE_ABSENT = "Update_OfAnAbsentItem_RecordsAProblem";

	private const string KEYED = "ContainerVerb_FromAKeyedBuilder_RecordsInformation";

	private const string OWNER = DriverScopes.OWNER;

	/// <summary>Gets the pairs of verbs and the scenarios that apply to each, as theory data.</summary>
	public static TheoryData<string, string> Cases { get; } = new()
	{
		{ "driver", ADD_TWICE },
		{ "driver", REMOVE_ABSENT },
		{ "driver", UPDATE_ABSENT },
		{ "driver", KEYED },
		{ "driver-group", REMOVE_ABSENT },
		{ "alias", ADD_TWICE },
		{ "alias", REMOVE_ABSENT },
		{ "alias", KEYED },
		{ "command-set", ADD_TWICE },
		{ "command-set", REMOVE_ABSENT },
		{ "command-set", KEYED },
		{ "extension", ADD_TWICE },
		{ "extension", REMOVE_ABSENT },
		{ "extension", UPDATE_ABSENT },
		{ "extension", KEYED },
		{ "signature", ADD_TWICE },
		{ "signature", REMOVE_ABSENT },
		{ "signature", KEYED },
	};

	/// <summary>
	/// Verifies that the verbs of a pair of the drivers scope keep the contract of the scenario.
	/// </summary>
	/// <param name="pair">The pair of verbs: <c>driver</c>, <c>alias</c>, <c>command-set</c>, <c>extension</c> or <c>signature</c>.</param>
	/// <param name="scenario">The name of the scenario of the contract.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(Cases))]
	public Task Scenario_OnAPairOfDriverVerbs_Passes(string pair, string scenario) =>
		FeatureVerbContractScenarios.Find(scenario).RunAsync(new DriverHarness(pair), TestContext.Current.CancellationToken);

	private sealed class DriverHarness(string pair) : IFeatureVerbContractHarness
	{
		private static readonly DetectionSignature _first = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };

		private static readonly DetectionSignature _second = new() { Command = "show version", Pattern = "Beta OS", Priority = 80 };

		private static readonly FrozenDictionary<string, PlainCommandSet> _sets = new Dictionary<string, PlainCommandSet>(StringComparer.Ordinal)
		{
			["command-set.acme_files"] = new PlainCommandSet("acme_files"),
			["command-set.beta_files"] = new PlainCommandSet("beta_files"),
		}.ToFrozenDictionary(StringComparer.Ordinal);

		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } = [Set(pair)];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}

		private static FeatureVerbSet Set(string pair) => pair switch
		{
			"driver" => new FeatureVerbSet
			{
				Seam = FeatureSeams.DRIVER,
				Scope = FeatureScope.Container,
				Keys = ["acme_os", "beta_os"],
				Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.Add(OWNER, DriverScopes.Definition(key))),
				Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.Remove(OWNER, key)),
				Update = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.Update(OWNER, key, static definition => definition)),
			},
			"driver-group" => new FeatureVerbSet
			{
				// The verb removes every driver of a group and reports the group, so this pair supplies Remove only, with the groups as its keys.
				Seam = FeatureSeams.DRIVER,
				Scope = FeatureScope.Container,
				Keys = ["AcmeGroup", "BetaGroup"],
				Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemoveGroup(OWNER, key)),
			},
			"alias" => new FeatureVerbSet
			{
				Seam = FeatureSeams.PLATFORM_DATA,
				Scope = FeatureScope.Container,
				Keys = ["alias.lab_generic", "alias.lab_other"],
				Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddAlias(key["alias.".Length..], "generic")),
				Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemoveAlias(key["alias.".Length..])),
			},
			"command-set" => new FeatureVerbSet
			{
				Seam = FeatureSeams.PLATFORM_DATA,
				Scope = FeatureScope.Container,
				Keys = [.. _sets.Keys],
				Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddFileTransferCommandSet(_sets[key])),
				Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemoveFileTransferCommandSet(key["command-set.".Length..])),
			},
			"extension" => new FeatureVerbSet
			{
				Seam = FeatureSeams.PLATFORM_DATA,
				Scope = FeatureScope.Container,
				Keys = ["extension.generic.acme.first", "extension.generic.acme.second"],
				Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddPlatformExtension("generic", new StubExtension(key["extension.generic.".Length..]))),
				Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemovePlatformExtension("generic", key["extension.generic.".Length..])),
				Update = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.UpdatePlatformExtension("generic", new StubExtension(key["extension.generic.".Length..]))),
			},
			"signature" => new FeatureVerbSet
			{
				Seam = FeatureSeams.PLATFORM_DATA,
				Scope = FeatureScope.Container,
				Keys = [DriverFeatureKeys.Signature("generic", _first), DriverFeatureKeys.Signature("generic", _second)],
				Add = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.AddDetectionSignature("generic", SignatureOf(key))),
				Remove = static (builder, key) => _ = builder.ConfigureDrivers(drivers => drivers.RemoveDetectionSignature("generic", SignatureOf(key))),
			},
			_ => throw new ArgumentOutOfRangeException(nameof(pair)),
		};

		private static DetectionSignature SignatureOf(string key) => string.Equals(key, DriverFeatureKeys.Signature("generic", _first), StringComparison.Ordinal) ? _first : _second;
	}
}
