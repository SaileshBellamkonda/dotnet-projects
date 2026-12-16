// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

public sealed partial class FortinetDataTests
{
	/// <summary>
	/// Verifies, for each line of the table, that the normalizer of a host that added the driver drops it or keeps it as the row says, with one ordinary line on either side that is never touched: the two rules apply to the platform and to no other family.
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
		string normalized = NormalizerOf(static drivers => drivers.AddFortinetDriver()).Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : $"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies, for each line that a host with the driver drops, that a host that did not add the driver keeps it: the rule comes with the verb of the package and with nothing else.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_OnAHostWithoutTheDriver_KeepsEveryHeaderComment(string deviceType, string line)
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
	/// Verifies, for each line that a host with the driver drops, that the normalizer made with the public constructor keeps it: that normalizer knows the built-in platforms of the core only, so it applies none of the data of a driver package.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_WithThePublicConstructor_KeepsEveryHeaderComment(string deviceType, string line)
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
	/// Verifies that a configuration text that holds both header comments is normalized to the text without them on a host with the driver, and to the text with them on a host without it, with the lines around them untouched.
	/// </summary>
	[Fact]
	public void Normalize_OfAConfigWithBothHeaders_DependsOnTheDriverOnly()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddFortinetDriver()).Normalize(BOTH_HEADERS, DEVICE_TYPE);
		string without = NormalizerOf(null).Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(STABLE_LINES, with);
		Assert.Equal(BOTH_HEADERS, without);
	}

	/// <summary>
	/// Verifies that an unknown device type, which applies every family, drops the header comments on a host with the driver, and that a missing device type does too.
	/// </summary>
	[Fact]
	public void Normalize_ForAnUnknownOrMissingDeviceType_OnAHostWithTheDriver_AppliesTheRulesOfEveryFamily()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddFortinetDriver());

		// Act
		string unknown = normalizer.Normalize(BOTH_HEADERS, "unknown_device");
		string missing = normalizer.Normalize(BOTH_HEADERS, null);

		// Assert
		Assert.Equal(STABLE_LINES, unknown);
		Assert.Equal(STABLE_LINES, missing);
	}

	/// <summary>
	/// Verifies that the platform is the family <c>fortios</c> on a host with the driver and every family on a host without it: a line that only another family drops, here the line of a rule that a host wrote for another family, is kept for the device type of the platform while the driver is
	/// registered, and dropped once it is not, because the device type then resolves to every family.
	/// </summary>
	[Fact]
	public void Normalize_OfALineOfAnotherFamily_ReachesTheDeviceTypeOfThePlatformOnlyWithoutTheDriver()
	{
		// Arrange
		FamilyVolatileLineRule otherFamilyRule = new(ConfigFamilyId.FromName("probe_rule_family"), @"^# probe \d+$", "A line of another family.");
		const string INPUT = "hostname r1\n# probe 5\nend";

		// Act
		string with = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddFortinetDriver())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, DEVICE_TYPE);
		string without = NormalizerOfHost(builder => builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, DEVICE_TYPE);

		// Assert
		Assert.Equal(INPUT, with);
		Assert.Equal("hostname r1\nend", without);
	}

	/// <summary>
	/// Verifies that the family rules carry the family <c>fortios</c>, the pattern with the inline option for letter case, and the evidence that says why the line is volatile: the two rules of the package, each with its own pattern and its own text.
	/// </summary>
	[Fact]
	public void Rules_OfFortiOs_HaveTheFamilyThePatternAndTheEvidence()
	{
		// Act
		FamilyVolatileLineRule version = FortinetConfigData.ConfigVersionRule;
		FamilyVolatileLineRule fileVersion = FortinetConfigData.ConfFileVerRule;

		// Assert
		Assert.Equal("fortios", version.Family.Name);
		Assert.Equal(@"(?i)^\s*#config-version=.*$", version.Pattern);
		Assert.Equal("FortiOS prints a header comment with model, firmware build and user; it varies with the firmware and the account that read it. Pinned by repository tests; no vendor document was found.", version.Evidence);
		Assert.Equal("fortios", fileVersion.Family.Name);
		Assert.Equal(@"(?i)^\s*#conf_file_ver=.*$", fileVersion.Pattern);
		Assert.Equal("FortiOS prints a configuration file version number in a header comment; it changes with firmware upgrades and restores. Pinned by repository tests; no vendor document was found.", fileVersion.Evidence);
		Assert.Equal("fortios", FortinetConfigData.Family.Name);
	}

	/// <summary>
	/// Verifies that the remove verb takes the rules out with the driver: the normalizer of a host that added the driver and removed it again hands out the text of a host that never added it, for the device type of the removed platform (which no platform describes
	/// any more), for a device type that no platform describes, and for two device types of platforms of other families (one of a family of its own, one of no family), and both header comments are kept.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("fortinet")]
	[InlineData("unknown_device")]
	[InlineData(ProbeDevices.OTHER_FAMILY)]
	[InlineData(ProbeDevices.NO_FAMILY)]
	public void Normalize_AfterTheDriverWasRemoved_GivesTheTextOfAHostThatNeverAddedIt(string deviceType)
	{
		// Arrange
		ConfigNormalizer never = NormalizerOf(null);
		ConfigNormalizer removed = NormalizerOf(static drivers => drivers.AddFortinetDriver().RemoveFortinetDriver());

		// Act
		string afterTheRemoval = removed.Normalize(BOTH_HEADERS, deviceType);

		// Assert
		Assert.Equal(never.Normalize(BOTH_HEADERS, deviceType), afterTheRemoval);
		Assert.Contains(VERSION_HEADER, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(FILE_VER_HEADER, afterTheRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rules are put back when the driver is added again after it was removed: the add verb puts the rules in force on every call, so the header comments are dropped again.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemovedAndAddedAgain_DropsTheHeaderCommentsAgain()
	{
		// Arrange
		ConfigNormalizer again = NormalizerOf(static drivers => drivers.AddFortinetDriver().RemoveFortinetDriver().AddFortinetDriver());

		// Act
		string normalized = again.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(STABLE_LINES, normalized);
	}

	/// <summary>
	/// Verifies that the remove verb takes out the two rules of the package and nothing else: a rule of the host for the same family, with another pattern, and the built-in patterns stay in force, while the header comments of the package come back. The removed
	/// platform resolves to every family, so the rule of the host and the built-in uptime pattern reach its device type.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemoved_KeepsTheRuleOfTheHostAndTheBuiltInPatterns()
	{
		// Arrange
		FamilyVolatileLineRule hostRule = new(ConfigFamilyId.FromName("fortios"), @"^# custom \d+$", "A line of the host.");
		const string INPUT = "hostname r1\n# custom 5\n# uptime 12 days\n" + VERSION_HEADER + "\nend";
		ConfigNormalizer normalizer = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddFortinetDriver())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(hostRule))
			.ConfigureDrivers(static drivers => drivers.RemoveFortinetDriver()));

		// Act
		string forTheRemovedPlatform = normalizer.Normalize(INPUT, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("hostname r1\n" + VERSION_HEADER + "\nend", forTheRemovedPlatform);
		Assert.Equal("hostname r1\n# custom 5\n" + VERSION_HEADER + "\nend", forAnotherFamily);
	}

	/// <summary>
	/// Verifies that the rules of the package are not built-in rules: a host that added the driver and then took the built-in volatile-line rules out still drops the header comments of a FortiOS configuration, while the built-in rules are gone (the line that the
	/// built-in uptime pattern drops is kept, for a device type of another family as for the platform).
	/// </summary>
	[Fact]
	public void Normalize_AfterTheBuiltInRulesWereRemoved_StillDropsTheHeaderCommentsOfAFortiOsConfig()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOfHost(static builder => builder
			.ConfigureDrivers(static drivers => drivers.AddFortinetDriver())
			.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

		// Act
		string forFortinet = normalizer.Normalize(BOTH_HEADERS_WITH_AN_UPTIME_LINE, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(BOTH_HEADERS_WITH_AN_UPTIME_LINE, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("# uptime 12 days\nconfig system global\nend", forFortinet);
		Assert.Equal(BOTH_HEADERS_WITH_AN_UPTIME_LINE, forAnotherFamily);
	}

	/// <summary>
	/// Documents a limitation of the removal: the remove verb of the drivers scope takes out the driver and not the two rules of the package, so for the device type of the removed platform, which now resolves to every family, the header comments are still dropped as
	/// before the call, and both family rules are still in force in the feature log. A host that wants the rules withdrawn with the driver calls <see cref="FortinetDriverExtensions.RemoveFortinetDriver"/>, which the other tests of this class cover.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveFortinetDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddFortinetDriver());
		ConfigNormalizer coreRemoved = NormalizerOf(static drivers => drivers.AddFortinetDriver().Remove(HOST_OWNER, DEVICE_TYPE));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddFortinetDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Act
		string afterTheCoreRemove = coreRemoved.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(BOTH_HEADERS, DEVICE_TYPE), afterTheCoreRemove);
		Assert.Equal(STABLE_LINES, afterTheCoreRemove);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
	}

	/// <summary>
	/// Documents the same limitation for the group verb of the drivers scope: <c>RemoveGroup</c> takes the driver out by the name of its group and not the two rules of the package, so for the device type of the removed platform, which now
	/// resolves to every family, the header comments are dropped as they were before the call, and both family rules are still in force in the feature log. <see cref="FortinetDriverExtensions.RemoveFortinetDriver"/> withdraws them.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveGroupOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveFortinetDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddFortinetDriver());
		ConfigNormalizer groupRemoved = NormalizerOf(static drivers => drivers.AddFortinetDriver().RemoveGroup(HOST_OWNER, "Fortinet"));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddFortinetDriver().RemoveGroup(HOST_OWNER, "Fortinet"));

		// Act
		string afterTheCoreRemoveGroup = groupRemoved.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(BOTH_HEADERS, DEVICE_TYPE), afterTheCoreRemoveGroup);
		Assert.Equal(STABLE_LINES, afterTheCoreRemoveGroup);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddFortinetDriver().RemoveGroup(HOST_OWNER, "Fortinet")).GetPortStateProfile(DEVICE_TYPE));
	}

	/// <summary>
	/// Verifies the configuration hash of one text whose header comments are written in several letter cases (<c>#CONF_FILE_VER</c>, <c>#Config-Version</c>, one of them indented), against the literals that the code before the rules moved into this package produced, for
	/// each device type of the host with the driver: the device types of the platform and the ones that apply every family drop the three comments and hash like the stable lines alone, and the other families keep them.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("fortinet", COMMENTS_DROPPED)]
	[InlineData("FORTINET", COMMENTS_DROPPED)]
	[InlineData(null, COMMENTS_DROPPED)]
	[InlineData("something_new", COMMENTS_DROPPED)]
	[InlineData(ProbeDevices.OTHER_FAMILY, COMMENTS_KEPT)]
	[InlineData(ProbeDevices.NO_FAMILY, COMMENTS_KEPT)]
	public void ComputeNormalized_OnAHostWithTheDriver_IsThePinnedHashOfTheCodeBeforeTheMove(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(HASHED_TEXT, deviceType, NormalizerOf(static drivers => drivers.AddFortinetDriver()));

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies that the same text hashes differently on a host without the driver, whose device type <c>fortinet</c> applies no rule of the platform: it keeps the three comments and gets the pinned hash of the text that keeps them, which is the hash that a device type of a family without such a rule
	/// gets.
	/// </summary>
	[Fact]
	public void ComputeNormalized_OnAHostWithoutTheDriver_KeepsTheCommentsAndHashesDifferently()
	{
		// Act
		string without = ConfigHash.ComputeNormalized(HASHED_TEXT, DEVICE_TYPE, NormalizerOf(null));
		string withTheDriver = ConfigHash.ComputeNormalized(HASHED_TEXT, DEVICE_TYPE, NormalizerOf(static drivers => drivers.AddFortinetDriver()));

		// Assert
		Assert.Equal(COMMENTS_KEPT, without);
		Assert.NotEqual(withTheDriver, without);
	}
}
