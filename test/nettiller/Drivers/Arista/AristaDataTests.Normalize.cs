// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

public sealed partial class AristaDataTests
{
	/// <summary>
	/// Verifies that the family rules carry the family <c>eos</c>, the pattern with the inline option for letter case, and the evidence that says why the line is volatile: the three rules of the package, each with its own pattern and its own text, and the three constants
	/// that the patterns are written from.
	/// </summary>
	[Fact]
	public void Rules_OfEos_HaveTheFamilyThePatternAndTheEvidence()
	{
		// Act
		FamilyVolatileLineRule time = AristaConfigData.TimeHeaderRule;
		FamilyVolatileLineRule command = AristaConfigData.CommandHeaderRule;
		FamilyVolatileLineRule modified = AristaConfigData.StartupConfigModifiedRule;

		// Assert
		Assert.Equal("eos", time.Family.Name);
		Assert.Equal(@"(?i)^\s*!\s*Time:.*$", time.Pattern);
		Assert.Equal("EOS prints the time of the read in a header comment; it differs on every read. Pinned by repository tests; no vendor document was found.", time.Evidence);
		Assert.Equal("eos", command.Family.Name);
		Assert.Equal(@"(?i)^\s*!\s*Command:.*$", command.Pattern);
		Assert.Equal("EOS prints a header comment that repeats the command that produced the output.", command.Evidence);
		Assert.Equal("eos", modified.Family.Name);
		Assert.Equal(@"(?i)^\s*!\s*Startup-config last modified at\b.*$", modified.Pattern);
		Assert.Equal("EOS prints a comment with the time and user of the last change to the startup configuration.", modified.Evidence);
		Assert.Equal("eos", AristaConfigData.Family.Name);
		Assert.Equal("eos", AristaConfigData.FAMILY_NAME);
		Assert.Equal(@"(?i)^\s*!\s*Time:.*$", AristaConfigData.TIME_HEADER_PATTERN);
		Assert.Equal(@"(?i)^\s*!\s*Command:.*$", AristaConfigData.COMMAND_HEADER_PATTERN);
		Assert.Equal(@"(?i)^\s*!\s*Startup-config last modified at\b.*$", AristaConfigData.STARTUP_CONFIG_MODIFIED_PATTERN);
	}

	/// <summary>
	/// Verifies, for each line of the table, that the normalizer of a host that added the driver drops it or keeps it as the row says, with one ordinary line on either side that is never touched: the three rules apply to the platform of the vendor and to no other family.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(ShapeRows))]
	public void Normalize_OnAHostWithTheDriver_DropsOrKeepsTheHeaderComments(string deviceType, string line, bool dropped)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = NormalizerOf(static drivers => drivers.AddAristaDriver()).Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : $"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies, for each line of the table that a host with the driver drops and that is dropped for the family <c>eos</c> only, that the same decision is made by the test that asks whether a line is volatile for the device type.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void IsVolatileLine_OnAHostWithTheDriver_IsTrueForTheDroppedLines(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);

		// Act
		bool volatileLine = NormalizerOf(static drivers => drivers.AddAristaDriver()).IsVolatileLine(line, deviceType);

		// Assert
		Assert.True(volatileLine);
	}

	/// <summary>
	/// Verifies, for each line that a host with the driver drops, that the normalizer made with the public constructor does not drop it for the device type of the platform when only the three rules of the package would: that normalizer knows the built-in platforms of the
	/// core only, so it applies none of the data of a driver package, and the lines that it does drop are the ones that a built-in pattern of another family takes for a device type that no platform describes.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_WithThePublicConstructor_AppliesNoRuleOfThePackage(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string withTheDriver = NormalizerOf(static drivers => drivers.AddAristaDriver()).Normalize(input, deviceType);
		string publicConstructor = new ConfigNormalizer().Normalize(input, deviceType);
		string withoutTheDriver = NormalizerOf(null).Normalize(input, deviceType);

		// Assert
		Assert.Equal("hostname r1\nend", withTheDriver);
		Assert.Equal(withoutTheDriver, publicConstructor);
	}

	/// <summary>
	/// Verifies, for the lines that no built-in pattern of another family takes, that a host that did not add the driver keeps them for the device type of the platform, which then resolves to every family: the time header with a space, the command header with a space, and the
	/// startup-config line, which only the three rules of the package know.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData(TIME_HEADER)]
	[InlineData(COMMAND_HEADER)]
	[InlineData(MODIFIED_HEADER)]
	[InlineData("! TIME: Tue Jan  1 00:00:00 2030")]
	[InlineData("! Startup-config last modified at")]
	public void Normalize_OnAHostWithoutTheDriver_KeepsTheLinesOnlyTheRulesOfThePackageKnow(string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string without = NormalizerOf(null).Normalize(input, DEVICE_TYPE);
		string with = NormalizerOf(static drivers => drivers.AddAristaDriver()).Normalize(input, DEVICE_TYPE);

		// Assert
		Assert.Equal(input, without);
		Assert.Equal("hostname r1\nend", with);
	}

	/// <summary>
	/// Verifies that a configuration text that holds the three kinds of line is normalized to the text without them on a host with the driver, for the device type of the platform, and to the text with them on a host without the driver, with the lines around them untouched.
	/// </summary>
	[Fact]
	public void Normalize_OfAConfigWithAllThreeKindsOfLine_DependsOnTheDriverOnly()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddAristaDriver()).Normalize(WITH_HEADERS, DEVICE_TYPE);
		string without = NormalizerOf(null).Normalize(WITH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(STABLE_LINES, with);
		Assert.Equal(WITH_HEADERS, without);
	}

	/// <summary>
	/// Verifies that an unknown device type, which applies every family, drops the header comments on a host with the driver, and that a missing device type does too.
	/// </summary>
	[Fact]
	public void Normalize_ForAnUnknownOrMissingDeviceType_OnAHostWithTheDriver_AppliesTheRulesOfEveryFamily()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddAristaDriver());

		// Act
		string unknown = normalizer.Normalize(WITH_HEADERS, "unknown_device");
		string missing = normalizer.Normalize(WITH_HEADERS, null);

		// Assert
		Assert.Equal(STABLE_LINES, unknown);
		Assert.Equal(STABLE_LINES, missing);
	}

	/// <summary>
	/// Verifies that the platform is the family <c>eos</c> on a host with the driver and every family on a host without it: a line that only another family drops, here the line of a rule that a host wrote for another family, is kept for the device type of the platform while the driver is registered and dropped
	/// once it is not.
	/// </summary>
	[Fact]
	public void Normalize_OfALineOfAnotherFamily_ReachesTheDeviceTypeOfThePlatformOnlyWithoutTheDriver()
	{
		// Arrange
		FamilyVolatileLineRule otherFamilyRule = new(ConfigFamilyId.FromName("probe_rule_family"), @"^# probe \d+$", "A line of another family.");
		const string INPUT = "hostname r1\n# probe 5\nend";

		// Act
		string with = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddAristaDriver())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, DEVICE_TYPE);
		string without = NormalizerOfHost(builder => builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, DEVICE_TYPE);

		// Assert
		Assert.Equal(INPUT, with);
		Assert.Equal("hostname r1\nend", without);
	}

	/// <summary>
	/// Verifies that the verb that removes the driver takes the rules out with it: the normalizer of a host that added the driver and removed it again hands out the text of a host that never added it, for the device type of the platform (which no platform describes any more),
	/// for a device type that no platform describes, and for two device types of platforms of other families (one of a family of its own, one of no family), and the three kinds of line are kept.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("arista_eos")]
	[InlineData("unknown_device")]
	[InlineData(ProbeDevices.OTHER_FAMILY)]
	[InlineData(ProbeDevices.NO_FAMILY)]
	public void Normalize_AfterTheDriverWasRemoved_GivesTheTextOfAHostThatNeverAddedIt(string deviceType)
	{
		// Arrange
		ConfigNormalizer never = NormalizerOf(null);
		ConfigNormalizer removed = NormalizerOf(static drivers => drivers.AddAristaDriver().RemoveAristaDriver());

		// Act
		string afterTheRemoval = removed.Normalize(WITH_HEADERS, deviceType);

		// Assert
		Assert.Equal(never.Normalize(WITH_HEADERS, deviceType), afterTheRemoval);
		Assert.Contains(TIME_HEADER, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(COMMAND_HEADER, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(MODIFIED_HEADER, afterTheRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rules are put back when the driver is added again after it was removed: the add verb puts the rules in force on every call, so the header comments are dropped again.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemovedAndAddedAgain_DropsTheHeaderCommentsAgain()
	{
		// Arrange
		ConfigNormalizer again = NormalizerOf(static drivers => drivers.AddAristaDriver().RemoveAristaDriver().AddAristaDriver());

		// Act
		string normalized = again.Normalize(WITH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(STABLE_LINES, normalized);
	}

	/// <summary>
	/// Verifies that the verb that removes the driver takes out the three rules of the package and nothing else: a rule of the host for the same family, with another pattern, and the built-in patterns stay in force, while the header comments of the package come back. The
	/// removed platform resolves to every family, so the rule of the host and the built-in uptime pattern reach its device type.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemoved_KeepsTheRuleOfTheHostAndTheBuiltInPatterns()
	{
		// Arrange
		FamilyVolatileLineRule hostRule = new(ConfigFamilyId.FromName("eos"), @"^# custom \d+$", "A line of the host.");
		const string INPUT = "hostname r1\n# custom 5\n# uptime 12 days\n" + COMMAND_HEADER + "\nend";
		ConfigNormalizer normalizer = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddAristaDriver())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(hostRule))
			.ConfigureDrivers(static drivers => drivers.RemoveAristaDriver()));

		// Act
		string forTheRemovedPlatform = normalizer.Normalize(INPUT, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("hostname r1\n" + COMMAND_HEADER + "\nend", forTheRemovedPlatform);
		Assert.Equal("hostname r1\n# custom 5\n" + COMMAND_HEADER + "\nend", forAnotherFamily);
	}

	/// <summary>
	/// Verifies that the rules of the package are not built-in rules: a host that added the driver and then took the built-in volatile-line rules out still drops the header comments of an EOS configuration, while the built-in rules are gone (the line that the built-in
	/// uptime pattern drops is kept, for a device type of another family as for the platform).
	/// </summary>
	[Fact]
	public void Normalize_AfterTheBuiltInRulesWereRemoved_StillDropsTheHeaderCommentsOfAnEosConfig()
	{
		// Arrange
		const string INPUT = "# uptime 12 days\n" + TIME_HEADER + "\n" + COMMAND_HEADER + "\n" + MODIFIED_HEADER + "\nhostname r1";
		ConfigNormalizer normalizer = NormalizerOfHost(static builder => builder
			.ConfigureDrivers(static drivers => drivers.AddAristaDriver())
			.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

		// Act
		string forArista = normalizer.Normalize(INPUT, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("# uptime 12 days\nhostname r1", forArista);
		Assert.Equal(INPUT, forAnotherFamily);
	}

	/// <summary>
	/// Documents a limitation of the removal: the remove verb of the drivers scope takes out the driver and not the three rules of the package, so for the device type of the removed platform, which now resolves to every family, the header comments are still dropped as before
	/// the call, and the three family rules are still in force in the feature log. A host that wants the rules withdrawn with the driver calls <see cref="AristaDriverExtensions.RemoveAristaDriver"/>, which the other tests of this class cover.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveAristaDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddAristaDriver());
		ConfigNormalizer coreRemoved = NormalizerOf(static drivers => drivers.AddAristaDriver().Remove(HOST_OWNER, DEVICE_TYPE));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddAristaDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Act
		string afterTheCoreRemove = coreRemoved.Normalize(WITH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(WITH_HEADERS, DEVICE_TYPE), afterTheCoreRemove);
		Assert.Equal(STABLE_LINES, afterTheCoreRemove);
		Assert.Equal(3, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddAristaDriver().Remove(HOST_OWNER, DEVICE_TYPE)).GetPortStateProfile(DEVICE_TYPE));
	}

	/// <summary>
	/// Documents the same limitation for the group verb of the drivers scope: <c>RemoveGroup</c> takes the driver out by the name of its group and not the three rules of the package, so for the device type of the removed platform, which now resolves to every family, the
	/// header comments are dropped as they were before the call, and the three family rules are still in force in the feature log. <see cref="AristaDriverExtensions.RemoveAristaDriver"/> withdraws them.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveGroupOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveAristaDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddAristaDriver());
		ConfigNormalizer groupRemoved = NormalizerOf(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, "Arista"));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, "Arista"));

		// Act
		string afterTheCoreRemoveGroup = groupRemoved.Normalize(WITH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(WITH_HEADERS, DEVICE_TYPE), afterTheCoreRemoveGroup);
		Assert.Equal(STABLE_LINES, afterTheCoreRemoveGroup);
		Assert.Equal(3, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, "Arista")).GetPortStateProfile(DEVICE_TYPE));
	}
}
