// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

public sealed partial class CiscoDataTests
{
	/// <summary>
	/// Verifies, for each line of the matrix, the device types of a host that added the four drivers that drop it: the line of a rule is dropped by the device types of the family of the rule and by the device type that no description covers (every family), and by no device
	/// type of another family; the line that a rule of the package takes is dropped for the aliases of the platform and for the names that the prefix switches send to the family, and a look-alike that the rule must not take is dropped for none. A device type that no platform of the host describes (here
	/// every one of another vendor) resolves to every family, so it drops the line of every rule.
	/// </summary>
	/// <param name="line">The line.</param>
	/// <param name="droppedTypeList">The device types of the matrix that drop the line, separated by commas; empty for none.</param>
	[Theory]
	[InlineData("Building configuration...", IOS_TYPES + ",cisco_xr," + ALL_TYPES)]
	[InlineData("  Building configuration...   ", IOS_TYPES + ",cisco_xr," + ALL_TYPES)]
	[InlineData("Building configuration..", "")]
	[InlineData("Current configuration : 1234 bytes", IOS_TYPES + "," + ALL_TYPES)]
	[InlineData("Current configuration : bytes", "")]
	[InlineData("Using 12 out of 34 bytes, uncompressed", IOS_TYPES + "," + ALL_TYPES)]
	[InlineData("Using 12 out of bytes", "")]
	[InlineData("! Last configuration change at 12:34:56 UTC Mon Jan  1 2024 by admin", IOS_TYPES + "," + ALL_TYPES)]
	[InlineData("! No configuration change since last restart", IOS_TYPES + "," + ALL_TYPES)]
	[InlineData("! Last configuration change at 12:34:56 UTC Mon Jan  1 2024 by", "")]
	[InlineData("! NVRAM config last updated at 12:34:56 UTC Mon Jan  1 2024 by admin", IOS_TYPES + "," + ALL_TYPES)]
	[InlineData("! NVRAM config last updated", "")]
	[InlineData("ntp clock-period 17179869", IOS_TYPES + "," + ALL_TYPES)]
	[InlineData("ntp clock-period x", "")]
	[InlineData("!! Last configuration change at 12:34:56 UTC Mon Jan 01 2024 by admin", "cisco_xr," + ALL_TYPES)]
	[InlineData("!! Last configuration change at 12:34:56 UTC Mon Jan 01 2024", "")]
	[InlineData("Mon Jan  1 12:34:56.789 UTC", "cisco_xr," + ALL_TYPES)]
	[InlineData("Mon Jan  1 12:34:56.789", "")]
	[InlineData("!Command: show running-config", "cisco_nxos," + ALL_TYPES)]
	[InlineData("!Commands: show running-config", "")]
	[InlineData("!Time: Mon Jan  1 12:34:56 2024", "cisco_nxos," + ALL_TYPES)]
	[InlineData("!Timestamp: Mon Jan  1 12:34:56 2024", "")]
	[InlineData("!Running configuration last done at: Mon Jan  1 12:34:56 2024", "cisco_nxos," + ALL_TYPES)]
	[InlineData("!Running configuration last done: Mon Jan  1 12:34:56 2024", "")]
	[InlineData("!Startup config saved at: Mon Jan  1 12:34:56 2024", "cisco_nxos," + ALL_TYPES)]
	[InlineData("!Startup config saved: Mon Jan  1 12:34:56 2024", "")]
	[InlineData(": Saved", "cisco_asa,cisco_ftd," + ALL_TYPES)]
	[InlineData(": Saved by admin", "")]
	[InlineData(": Written by admin at 12:34:56.789 UTC Mon Jan 1 2024", "cisco_asa,cisco_ftd," + ALL_TYPES)]
	[InlineData(": Written bytes", "")]
	[InlineData("Cryptochecksum:7a4d9b1c8c1e2f3d", "cisco_asa,cisco_ftd," + ALL_TYPES)]
	[InlineData("Cryptochecksum:7a4d9b1g", "")]
	public void Normalize_OnAHostWithTheFourDrivers_DropsALineOnlyForTheDeviceTypesOfItsFamilyAndOfEveryFamily(string line, string droppedTypeList)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(droppedTypeList);
		string[] droppedTypes = droppedTypeList.Length == 0 ? [] : droppedTypeList.Split(',');
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddCiscoDrivers());
		string input = $"hostname r1\n{line}\nend";

		// Act
		string[] actual = [.. _matrixTypes.Where(type => normalizer.Normalize(input, type) == "hostname r1\nend")];

		// Assert
		Assert.Equal([.. _matrixTypes.Where(type => droppedTypes.Contains(type, StringComparer.Ordinal))], actual);
		Assert.All(droppedTypes, type => Assert.Contains(type, _matrixTypes));
		Assert.All(_matrixTypes.Except(actual), type => Assert.Equal($"hostname r1\n{line.TrimEnd()}\nend", normalizer.Normalize(input, type)));
	}

	/// <summary>
	/// Verifies how a device type resolves to a config family on each host of the table, read through the probe line of each family that the normalizer of the host drops for it: on a host with the four drivers the platforms and their aliases resolve to their family, the
	/// name <c>cisco_ftd</c> to the ASA, the names that start with <c>cisco_ios</c> or <c>cisco_xe</c> and name no platform to IOS (so <c>cisco_iosxr</c> is IOS and not IOS XR), and every other device type, a missing one included, to every family; after the removal of the
	/// drivers the switches still send the names of IOS and <c>cisco_ftd</c> to their family, which then holds no rule, and the platforms that were removed resolve to every family; and a verb of the drivers scope of NetTiller.Core that removes a driver leaves its rules in force.
	/// </summary>
	/// <param name="host">The host, named by what it called.</param>
	/// <param name="deviceType">The device type; <see langword="null"/> for a missing one.</param>
	/// <param name="dropped">The names of the probe lines that are dropped, separated by commas, in the order ios, iosxr, nxos, asa; empty when none is.</param>
	[Theory]
	[MemberData(nameof(ResolutionRows))]
	public void Normalize_ForADeviceType_DropsTheProbeLinesOfTheFamilyItResolvesTo(string host, string? deviceType, string dropped)
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(HostOf(host));

		// Act
		string actual = DroppedProbes(normalizer, deviceType);

		// Assert
		Assert.Equal(dropped, actual);
	}

	/// <summary>
	/// Verifies that a host that did not call a verb of the package and the normalizer that is made with the public constructor know none of the data: the probe lines of the four Cisco families are kept for every device type, since the core holds no rule of a vendor family.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> for a missing one.</param>
	/// <param name="dropped">The names of the probe lines that are dropped, separated by commas; empty when none is.</param>
	[Theory]
	[InlineData("cisco_ios", "")]
	[InlineData("cisco_xr", "")]
	[InlineData("cisco_nxos", "")]
	[InlineData("cisco_asa", "")]
	[InlineData("cisco_ftd", "")]
	[InlineData("acme_os", "")]
	[InlineData(null, "")]
	[InlineData("arista_eos", "")]
	[InlineData("linux", "")]
	public void Normalize_WithoutTheVerbsOfThePackage_KeepsEveryCiscoProbeLine(string? deviceType, string dropped)
	{
		// Arrange
		ConfigNormalizer plain = NormalizerOf(null);
		ConfigNormalizer publicConstructor = new();

		// Act
		string onTheHost = DroppedProbes(plain, deviceType);
		string withTheConstructor = DroppedProbes(publicConstructor, deviceType);

		// Assert
		Assert.Equal(dropped, onTheHost);
		Assert.Equal(dropped, withTheConstructor);
	}

	/// <summary>
	/// Verifies that the switches belong to the verb of their family: on a host that added the driver of IOS XR only, a name that starts with <c>cisco_ios</c> and the name <c>cisco_ftd</c> are sent to no family, so they resolve to every family, which holds the one rule that
	/// is in force.
	/// </summary>
	[Fact]
	public void Normalize_OnAHostWithOnlyTheIosXrDriver_AppliesNoSwitchOfIos()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddCiscoXrDriver());

		// Act
		string forIosLab = DroppedProbes(normalizer, "cisco_ios_lab");
		string forFtd = DroppedProbes(normalizer, "cisco_ftd");

		// Assert
		Assert.Equal("iosxr", forIosLab);
		Assert.Equal("iosxr", forFtd);
	}

	/// <summary>
	/// Verifies that the verbs of the package take out the rules of the family and nothing else: a rule of the host for the family of IOS with another pattern stays in force after the removal of all four drivers, for the names that the switches still send to IOS, while the
	/// probe line of the package is kept; a rule of the host for another family does not apply to IOS, and applies to the device type of the removed platform, which resolves to every family.
	/// </summary>
	[Fact]
	public void Normalize_AfterRemoveCiscoDrivers_KeepsTheRulesOfTheHostForTheFamiliesOfThePackage()
	{
		// Arrange
		FamilyVolatileLineRule iosRule = new(ConfigFamilyId.FromName("ios"), @"^# custom \d+$", "A line of the host.");
		FamilyVolatileLineRule otherRule = new(ConfigFamilyId.FromName("acme"), @"^# other \d+$", "A line of the host.");
		const string INPUT = "hostname r1\n# custom 5\n# other 6\n" + IOS_PROBE + "\nend";
		ConfigNormalizer normalizer = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddCiscoDrivers())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(iosRule).AddFamilyVolatileLineRule(otherRule))
			.ConfigureDrivers(static drivers => drivers.RemoveCiscoDrivers()));

		// Act
		string forIos = normalizer.Normalize(INPUT, "cisco_ios");
		string forTheRemovedPlatform = normalizer.Normalize(INPUT, "cisco_xr");

		// Assert
		Assert.Equal("hostname r1\n# other 6\n" + IOS_PROBE + "\nend", forIos);
		Assert.Equal("hostname r1\n" + IOS_PROBE + "\nend", forTheRemovedPlatform);
	}

	/// <summary>
	/// Verifies that the rules of the package are not built-in rules: a host that added the drivers and then took the built-in volatile-line rules out still drops the probe lines of the four families for the device types of the package, while the built-in rules are gone
	/// (the core holds no vendor rule to keep).
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="dropped">The names of the probe lines that are dropped, separated by commas; empty when none is.</param>
	[Theory]
	[InlineData("cisco_ios", "ios")]
	[InlineData("cisco_xr", "iosxr")]
	[InlineData("cisco_nxos", "nxos")]
	[InlineData("cisco_asa", "asa")]
	[InlineData("cisco_ftd", "asa")]
	[InlineData("acme_os", "ios,iosxr,nxos,asa")]
	public void Normalize_AfterTheBuiltInRulesWereRemoved_StillDropsTheProbeLinesOfThePackage(string deviceType, string dropped)
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOfHost(static builder => builder
			.ConfigureDrivers(static drivers => drivers.AddCiscoDrivers())
			.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

		// Act
		string actual = DroppedProbes(normalizer, deviceType);

		// Assert
		Assert.Equal(dropped, actual);
	}

	/// <summary>
	/// Documents a limitation of the removal: the remove verb of the drivers scope takes out the driver and not the rules of its family, so the device type of the removed platform, which now resolves to every family, drops the probe lines of every family that has a rule in
	/// force, as before the call, and the rules are still in force in the feature log. A host that wants the rules withdrawn with the driver calls the remove verb of the package, which the other tests of this class cover.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveOfADriver_StillDropsTheProbeLinesOfItsFamily_DocumentedLimitationUseTheRemoveVerbOfThePackage()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddCiscoDrivers().Remove(HOST_OWNER, "cisco_nxos"));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddCiscoDrivers().Remove(HOST_OWNER, "cisco_nxos"));

		// Act
		string forTheRemovedPlatform = DroppedProbes(normalizer, "cisco_nxos");

		// Assert
		Assert.Equal("ios,iosxr,nxos,asa", forTheRemovedPlatform);
		Assert.Equal(16, catalog.Effective.Count(IsFamilyRule));
		Assert.DoesNotContain(catalog.History, static record => IsFamilyRule(record) && record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Documents the same limitation for the group verb of the drivers scope: <c>RemoveGroup</c> takes the drivers out by the name of their group and not the rules of their families, so the device types of the removed platforms resolve to every family and drop the probe lines
	/// of every family, the names of IOS and <c>cisco_ftd</c> still resolve to their families through the switches, and the sixteen rules are still in force in the feature log.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveGroupOfTheDrivers_StillDropsTheProbeLines_DocumentedLimitationUseTheRemoveVerbOfThePackage()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddCiscoDrivers().RemoveGroup("Cisco"));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddCiscoDrivers().RemoveGroup("Cisco"));

		// Act
		string forXr = DroppedProbes(normalizer, "cisco_xr");
		string forIos = DroppedProbes(normalizer, "cisco_ios");
		string forFtd = DroppedProbes(normalizer, "cisco_ftd");

		// Assert
		Assert.Equal("ios,iosxr,nxos,asa", forXr);
		Assert.Equal("ios", forIos);
		Assert.Equal("asa", forFtd);
		Assert.Equal(16, catalog.Effective.Count(IsFamilyRule));
	}

	/// <summary>
	/// Verifies that the rules are put in force on every call of an add verb: after the four drivers were removed and one was added again, the rules of its family are in force again for the device types that resolve to it, and the other families have none.
	/// </summary>
	[Fact]
	public void Normalize_AfterRemoveCiscoDriversAndAnAddOfOneDriver_DropsTheProbeLinesOfThatFamilyAgain()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddCiscoDrivers().RemoveCiscoDrivers().AddCiscoNxosDriver());

		// Act
		string forNxos = DroppedProbes(normalizer, "cisco_nxos");
		string forIos = DroppedProbes(normalizer, "cisco_ios");
		string forAnother = DroppedProbes(normalizer, "acme_os");

		// Assert
		Assert.Equal("nxos", forNxos);
		Assert.Equal(string.Empty, forIos);
		Assert.Equal("nxos", forAnother);
	}

	/// <summary>
	/// Verifies that putting a family in force that is none of the four changes nothing: the call, here made with a family of another vendor, records no rule and no switch, and returns the scope that it was given.
	/// </summary>
	[Fact]
	public void AddRules_ForAFamilyThatIsNoneOfTheFour_PutsNothingInForceAndReturnsTheScope()
	{
		// Arrange
		CatalogView plain = CatalogOf(static _ => { });
		IConfigRulesBuilder? given = null;
		IConfigRulesBuilder? returned = null;

		// Act
		CatalogView probed = CatalogOf(drivers => drivers.ConfigureConfigRules(rules =>
		{
			given = rules;
			returned = CiscoConfigData.AddRules(rules, ConfigFamilyId.FromName("probe_family"));
		}));

		// Assert
		Assert.NotNull(given);
		Assert.Same(given, returned);
		Assert.Equal(plain.History, probed.History);
		Assert.Equal(plain.Effective, probed.Effective);
		Assert.DoesNotContain(probed.History, static record => IsFamilyRule(record) || record.Key.StartsWith("family-prefix.", StringComparison.Ordinal) || record.Key.StartsWith("family-name.", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the two internal entry points that the verbs call check their argument first and name it.
	/// </summary>
	[Fact]
	public void AddRulesAndRemoveRules_WithoutTheRulesScope_ThrowAndNameTheScope()
	{
		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentNullException>(static () => CiscoConfigData.AddRules(null!, CiscoConfigData.IosFamily)).ParamName,
			Assert.Throws<ArgumentNullException>(static () => CiscoConfigData.RemoveRules(null!, CiscoConfigData.AsaFamily)).ParamName,
		];

		// Assert
		Assert.Equal(["rules", "rules"], names);
	}
}
