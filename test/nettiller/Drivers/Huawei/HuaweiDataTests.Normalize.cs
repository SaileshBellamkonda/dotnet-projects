// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

public sealed partial class HuaweiDataTests
{
	/// <summary>
	/// Verifies that the family rules carry the family <c>vrp</c>, the pattern with the inline option for letter case, and the evidence that says why the line is volatile: the two rules of the package, each with its own pattern and its own text.
	/// </summary>
	[Fact]
	public void Rules_OfVrp_HaveTheFamilyThePatternAndTheEvidence()
	{
		// Act
		FamilyVolatileLineRule last = HuaweiConfigData.LastConfigurationRule;
		FamilyVolatileLineRule stamp = HuaweiConfigData.TimestampLineRule;

		// Assert
		Assert.Equal("vrp", last.Family.Name);
		Assert.Equal(@"(?i)^\s*!Last configuration was (?:updated|saved) at\b.*$", last.Pattern);
		Assert.Equal("VRP prints a comment with the time of the last change or save; it moves with every save.", last.Evidence);
		Assert.Equal("vrp", stamp.Family.Name);
		Assert.Equal(@"(?i)^\s*\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}(?:\.\d{1,3})?\s?(?:[+-]\d{2}:\d{2})?\s*$", stamp.Pattern);
		Assert.Equal("VRP prints a time stamp on a line of its own inside the output; it differs on every read. Pinned by repository tests; no vendor document was found.", stamp.Evidence);
		Assert.Equal("vrp", HuaweiConfigData.Family.Name);
		Assert.Equal("vrp", HuaweiConfigData.FAMILY_NAME);
	}

	/// <summary>
	/// Verifies, for each line of the table, that the normalizer of a host that added both drivers drops it or keeps it as the row says, with one ordinary line on either side that is never touched: the two rules apply to the platforms of the vendor, to a device type that no
	/// platform describes, and to no other family.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(ShapeRows))]
	public void Normalize_OnAHostWithTheDrivers_DropsOrKeepsTheVolatileLines(string deviceType, string line, bool dropped)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = NormalizerOf(static drivers => drivers.AddHuaweiDrivers()).Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : $"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies, for each line that a host with the drivers drops, that a host that added the driver of VRPv8 only and a host that added the driver of VRP only drop it too: every add verb puts the two rules in force, so neither host needs the other driver.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_OnAHostWithOneDriver_DropsTheSameLines(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string withVrp = NormalizerOf(static drivers => drivers.AddHuaweiDriver()).Normalize(input, deviceType);
		string withVrpv8 = NormalizerOf(static drivers => drivers.AddHuaweiVrpv8Driver()).Normalize(input, deviceType);

		// Assert
		Assert.Equal("hostname r1\nend", withVrp);
		Assert.Equal("hostname r1\nend", withVrpv8);
	}

	/// <summary>
	/// Verifies, for each line that a host with the drivers drops, that a host that did not add the drivers keeps it: the rule comes with the verbs of the package and with nothing else, and the device types of the vendor resolve to every family, which holds no rule that drops
	/// the line.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_OnAHostWithoutTheDrivers_KeepsEveryVolatileLine(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = NormalizerOf(null).Normalize(input, deviceType);

		// Assert
		Assert.Equal($"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies, for each line that a host with the drivers drops, that the normalizer made with the public constructor keeps it: that normalizer knows the built-in platforms of the core only, so it applies none of the data of a driver package.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_WithThePublicConstructor_KeepsEveryVolatileLine(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = new ConfigNormalizer().Normalize(input, deviceType);

		// Assert
		Assert.Equal($"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies that a configuration text that holds both kinds of line is normalized to the text without them on a host with the drivers, for every device type of the vendor, and to the text with them on a host without the drivers, with the lines around them untouched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	public void Normalize_OfAConfigWithBothKindsOfLine_DependsOnTheDriversOnly(string deviceType)
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddHuaweiDrivers()).Normalize(WITH_VOLATILE_LINES, deviceType);
		string without = NormalizerOf(null).Normalize(WITH_VOLATILE_LINES, deviceType);

		// Assert
		Assert.Equal(STABLE_LINES, with);
		Assert.Equal(WITH_VOLATILE_LINES, without);
	}

	/// <summary>
	/// Verifies that an unknown device type, which applies every family, drops the volatile lines on a host with the drivers, and that a missing device type does too.
	/// </summary>
	[Fact]
	public void Normalize_ForAnUnknownOrMissingDeviceType_OnAHostWithTheDrivers_AppliesTheRulesOfEveryFamily()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddHuaweiDrivers());

		// Act
		string unknown = normalizer.Normalize(WITH_VOLATILE_LINES, "unknown_device");
		string missing = normalizer.Normalize(WITH_VOLATILE_LINES, null);

		// Assert
		Assert.Equal(STABLE_LINES, unknown);
		Assert.Equal(STABLE_LINES, missing);
	}

	/// <summary>
	/// Verifies that the platform of VRP is the family <c>vrp</c> on a host with the driver and every family on a host without it, and that the platform of VRPv8 is every family either way: a line that only another family drops, here the line of a rule that a host wrote for another family, is kept for the
	/// device type of VRP while the driver is registered and dropped once it is not, and dropped for the device type of VRPv8 in both cases.
	/// </summary>
	[Fact]
	public void Normalize_OfALineOfAnotherFamily_ReachesTheDeviceTypeOfVrpOnlyWithoutTheDriverAndTheDeviceTypeOfVrpv8Always()
	{
		// Arrange
		FamilyVolatileLineRule otherFamilyRule = new(ConfigFamilyId.FromName("probe_rule_family"), @"^# probe \d+$", "A line of another family.");
		const string INPUT = "hostname r1\n# probe 5\nend";

		// Act
		string vrpWith = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, VRP);
		string vrpWithout = NormalizerOfHost(builder => builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, VRP);
		string vrpv8With = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, VRPV8);
		string vrpv8Without = NormalizerOfHost(builder => builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, VRPV8);

		// Assert
		Assert.Equal(INPUT, vrpWith);
		Assert.Equal("hostname r1\nend", vrpWithout);
		Assert.Equal("hostname r1\nend", vrpv8With);
		Assert.Equal("hostname r1\nend", vrpv8Without);
	}

	/// <summary>
	/// Verifies that the verb that removes both drivers takes the rules out with them: the normalizer of a host that added both drivers and removed them again hands out the text of a host that never added them, for the device type of each removed platform (which no platform
	/// describes any more), for a device type that no platform describes, and for two device types of platforms of other families (one of a family of its own, one of no family), and both kinds of line are kept.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	[InlineData("unknown_device")]
	[InlineData(ProbeDevices.OTHER_FAMILY)]
	[InlineData(ProbeDevices.NO_FAMILY)]
	public void Normalize_AfterBothDriversWereRemoved_GivesTheTextOfAHostThatNeverAddedThem(string deviceType)
	{
		// Arrange
		ConfigNormalizer never = NormalizerOf(null);
		ConfigNormalizer removed = NormalizerOf(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers());

		// Act
		string afterTheRemoval = removed.Normalize(WITH_VOLATILE_LINES, deviceType);

		// Assert
		Assert.Equal(never.Normalize(WITH_VOLATILE_LINES, deviceType), afterTheRemoval);
		Assert.Contains(LAST_SAVED, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(STAMP, afterTheRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rules are put back when a driver is added again after both were removed: every add verb puts the rules in force on every call, so the volatile lines are dropped again, for the device type of the driver that was added.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriversWereRemovedAndOneWasAddedAgain_DropsTheVolatileLinesAgain()
	{
		// Arrange
		ConfigNormalizer again = NormalizerOf(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers().AddHuaweiVrpv8Driver());

		// Act
		string normalized = again.Normalize(WITH_VOLATILE_LINES, VRPV8);

		// Assert
		Assert.Equal(STABLE_LINES, normalized);
	}

	/// <summary>
	/// Verifies that the verbs that remove one driver leave the rules in force: after the removal of the driver of VRP, or of the driver of VRPv8, or after the removal of either from a host that added only it, the volatile lines are still dropped for the device types of the
	/// vendor, which resolve to the platform that is left or to every family, and the two rules are still effective items in the feature log.
	/// </summary>
	/// <param name="verb">The name of the verb sequence.</param>
	[Theory]
	[InlineData("RemoveVrp")]
	[InlineData("RemoveVrpv8")]
	[InlineData("AddAndRemoveVrp")]
	[InlineData("AddAndRemoveVrpv8")]
	public void Normalize_AfterASingleRemoveVerb_StillDropsTheVolatileLines(string verb)
	{
		// Arrange
		Action<IDriversBuilder> configure = verb switch
		{
			"RemoveVrp" => static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDriver(),
			"RemoveVrpv8" => static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiVrpv8Driver(),
			"AddAndRemoveVrp" => static drivers => drivers.AddHuaweiDriver().RemoveHuaweiDriver(),
			"AddAndRemoveVrpv8" => static drivers => drivers.AddHuaweiVrpv8Driver().RemoveHuaweiVrpv8Driver(),
			_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown sequence."),
		};
		ConfigNormalizer normalizer = NormalizerOf(configure);
		CatalogView catalog = CatalogOf(configure);

		// Act
		string forVrp = normalizer.Normalize(WITH_VOLATILE_LINES, VRP);
		string forVrpv8 = normalizer.Normalize(WITH_VOLATILE_LINES, VRPV8);

		// Assert
		Assert.Equal(STABLE_LINES, forVrp);
		Assert.Equal(STABLE_LINES, forVrpv8);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
	}

	/// <summary>
	/// Verifies that the verb that removes both drivers takes out the two rules of the package and nothing else: a rule of the host for the same family, with another pattern, and the built-in patterns stay in force, while the volatile lines of the package come back. The removed
	/// platforms resolve to every family, so the rule of the host and the built-in uptime pattern reach their device types.
	/// </summary>
	[Fact]
	public void Normalize_AfterBothDriversWereRemoved_KeepsTheRuleOfTheHostAndTheBuiltInPatterns()
	{
		// Arrange
		FamilyVolatileLineRule hostRule = new(ConfigFamilyId.FromName("vrp"), @"^# custom \d+$", "A line of the host.");
		const string INPUT = "hostname r1\n# custom 5\n# uptime 12 days\n" + LAST_SAVED + "\nend";
		ConfigNormalizer normalizer = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(hostRule))
			.ConfigureDrivers(static drivers => drivers.RemoveHuaweiDrivers()));

		// Act
		string forTheRemovedPlatform = normalizer.Normalize(INPUT, VRP);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("hostname r1\n" + LAST_SAVED + "\nend", forTheRemovedPlatform);
		Assert.Equal("hostname r1\n# custom 5\n" + LAST_SAVED + "\nend", forAnotherFamily);
	}

	/// <summary>
	/// Verifies that the rules of the package are not built-in rules: a host that added the drivers and then took the built-in volatile-line rules out still drops the volatile lines of a VRP configuration, while the built-in rules are gone (the line that the built-in pattern of
	/// uptime pattern drops is kept, for a device type of another family as for the platform).
	/// </summary>
	[Fact]
	public void Normalize_AfterTheBuiltInRulesWereRemoved_StillDropsTheVolatileLinesOfAVrpConfig()
	{
		// Arrange
		const string INPUT = "# uptime 12 days\n" + LAST_SAVED + "\n" + STAMP + "\nsysname r1";
		ConfigNormalizer normalizer = NormalizerOfHost(static builder => builder
			.ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers())
			.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

		// Act
		string forHuawei = normalizer.Normalize(INPUT, VRP);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("# uptime 12 days\nsysname r1", forHuawei);
		Assert.Equal(INPUT, forAnotherFamily);
	}

	/// <summary>
	/// Documents a limitation of the removal: the remove verb of the drivers scope takes out the driver and not the two rules of the package, so for the device type of the removed platform, which now resolves to every family, the volatile lines are still dropped as before the
	/// call, and both family rules are still in force in the feature log. A host that wants the rules withdrawn with the drivers calls <see cref="HuaweiDriverExtensions.RemoveHuaweiDrivers"/>, which the other tests of this class cover.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveOfTheDrivers_StillDropsTheVolatileLines_DocumentedLimitationUseRemoveHuaweiDrivers()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddHuaweiDrivers());
		ConfigNormalizer coreRemoved = NormalizerOf(static drivers => drivers.AddHuaweiDrivers().Remove(HOST_OWNER, VRP).Remove(HOST_OWNER, VRPV8));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddHuaweiDrivers().Remove(HOST_OWNER, VRP).Remove(HOST_OWNER, VRPV8));

		// Act
		string afterTheCoreRemove = coreRemoved.Normalize(WITH_VOLATILE_LINES, VRP);

		// Assert
		Assert.Equal(present.Normalize(WITH_VOLATILE_LINES, VRP), afterTheCoreRemove);
		Assert.Equal(STABLE_LINES, afterTheCoreRemove);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddHuaweiDrivers().Remove(HOST_OWNER, VRP).Remove(HOST_OWNER, VRPV8)).GetPortStateProfile(VRP));
	}

	/// <summary>
	/// Documents the same limitation for the group verb of the drivers scope: <c>RemoveGroup</c> takes the drivers out by the name of their group and not the two rules of the package, so for the device types of the removed platforms, which now resolve to every family, the
	/// volatile lines are dropped as they were before the call, and both family rules are still in force in the feature log. <see cref="HuaweiDriverExtensions.RemoveHuaweiDrivers"/> withdraws them.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveGroupOfTheDrivers_StillDropsTheVolatileLines_DocumentedLimitationUseRemoveHuaweiDrivers()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddHuaweiDrivers());
		ConfigNormalizer groupRemoved = NormalizerOf(static drivers => drivers.AddHuaweiDrivers().RemoveGroup(HOST_OWNER, "Huawei"));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddHuaweiDrivers().RemoveGroup(HOST_OWNER, "Huawei"));

		// Act
		string afterTheCoreRemoveGroup = groupRemoved.Normalize(WITH_VOLATILE_LINES, VRP);

		// Assert
		Assert.Equal(present.Normalize(WITH_VOLATILE_LINES, VRP), afterTheCoreRemoveGroup);
		Assert.Equal(STABLE_LINES, afterTheCoreRemoveGroup);
		Assert.Equal(STABLE_LINES, groupRemoved.Normalize(WITH_VOLATILE_LINES, VRPV8));
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddHuaweiDrivers().RemoveGroup(HOST_OWNER, "Huawei")).GetPortStateProfile(VRPV8));
	}

	/// <summary>
	/// Verifies the configuration hash of one text whose volatile lines are written in several shapes (the comment of the last save and of the last update, one of them indented, and the time stamp bare, with a fraction and with an offset), against the literals that the code before
	/// the rules moved into this package produced, for each device type of a host with the drivers: the device types of the vendor and the ones that apply every family drop the four lines and hash like the stable lines alone, and the other families keep them.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("huawei", LINES_DROPPED)]
	[InlineData("HUAWEI", LINES_DROPPED)]
	[InlineData("huawei_vrp", LINES_DROPPED)]
	[InlineData("huawei_vrpv8", LINES_DROPPED)]
	[InlineData(null, LINES_DROPPED)]
	[InlineData("something_new", LINES_DROPPED)]
	[InlineData(ProbeDevices.OTHER_FAMILY, LINES_KEPT)]
	[InlineData(ProbeDevices.NO_FAMILY, LINES_KEPT)]
	public void ComputeNormalized_OnAHostWithTheDrivers_IsThePinnedHashOfTheCodeBeforeTheMove(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(HASHED_TEXT, deviceType, NormalizerOf(static drivers => drivers.AddHuaweiDrivers()));

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies that the same text hashes differently on a host without the drivers, whose device types of the vendor apply no rule of the package: it keeps the four lines and gets the pinned hash of the text that keeps them, which is the hash that a device type of a family
	/// without such a rule gets; and that the text without the four lines hashes to the hash of the text that dropped them.
	/// </summary>
	[Fact]
	public void ComputeNormalized_OnAHostWithoutTheDrivers_KeepsTheLinesAndHashesDifferently()
	{
		// Act
		string without = ConfigHash.ComputeNormalized(HASHED_TEXT, VRP, NormalizerOf(null));
		string withTheDrivers = ConfigHash.ComputeNormalized(HASHED_TEXT, VRP, NormalizerOf(static drivers => drivers.AddHuaweiDrivers()));
		string stable = ConfigHash.ComputeNormalized(HASHED_TEXT_WITHOUT_THE_LINES, VRP, NormalizerOf(null));
		string publicConstructor = ConfigHash.ComputeNormalized(HASHED_TEXT, VRP, new ConfigNormalizer());

		// Assert
		Assert.Equal(LINES_KEPT, without);
		Assert.Equal(LINES_KEPT, publicConstructor);
		Assert.NotEqual(withTheDrivers, without);
		Assert.Equal(LINES_DROPPED, withTheDrivers);
		Assert.Equal(LINES_DROPPED, stable);
	}
}
