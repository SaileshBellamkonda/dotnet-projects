// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

public sealed partial class JuniperDataTests
{
	/// <summary>
	/// Verifies, for each line of the table, that the normalizer of a host that added the driver drops it or keeps it as the row says, with one ordinary line on either side that is never touched: the two rules apply to the platform and to its alias and to no
	/// other family.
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
		string normalized = NormalizerOf(static drivers => drivers.AddJuniperDriver()).Normalize(input, deviceType);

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
	/// Verifies that a configuration text that holds both header comments is normalized to the text without them for each of the two device types of the platform on a host with the driver, and to the text with them on a host without it, with the lines around them
	/// untouched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("juniper")]
	public void Normalize_OfAConfigWithBothHeaders_DependsOnTheDriverOnly(string deviceType)
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddJuniperDriver()).Normalize(BOTH_HEADERS, deviceType);
		string without = NormalizerOf(null).Normalize(BOTH_HEADERS, deviceType);

		// Assert
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", with);
		Assert.Equal(BOTH_HEADERS, without);
	}

	/// <summary>
	/// Verifies that an unknown device type, which applies every family, drops the header comments on a host with the driver, and that a missing device type does too.
	/// </summary>
	[Fact]
	public void Normalize_ForAnUnknownOrMissingDeviceType_OnAHostWithTheDriver_AppliesTheRulesOfEveryFamily()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddJuniperDriver());

		// Act
		string unknown = normalizer.Normalize(BOTH_HEADERS, "unknown_device");
		string missing = normalizer.Normalize(BOTH_HEADERS, null);

		// Assert
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", unknown);
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", missing);
	}

	/// <summary>
	/// Verifies that the family rules carry the family <c>junos</c>, the pattern with the inline option for letter case, and the evidence that says why the line is volatile: the two rules of the package, each with its own pattern and its own text.
	/// </summary>
	[Fact]
	public void Rules_OfJunos_HaveTheFamilyThePatternAndTheEvidence()
	{
		// Act
		FamilyVolatileLineRule commit = JunosConfigData.LastCommitRule;
		FamilyVolatileLineRule changed = JunosConfigData.LastChangedRule;

		// Assert
		Assert.Equal("junos", commit.Family.Name);
		Assert.Equal(@"(?i)^\s*##\s*Last commit:.*$", commit.Pattern);
		Assert.Equal("Junos prints a comment with the time and user of the last commit; it changes on every commit.", commit.Evidence);
		Assert.Equal("junos", changed.Family.Name);
		Assert.Equal(@"(?i)^\s*##\s*Last changed:.*$", changed.Pattern);
		Assert.Equal("Junos prints a comment with the time of the last change; it changes on every edit.", changed.Evidence);
		Assert.Equal("junos", JunosConfigData.Family.Name);
	}

	/// <summary>
	/// Verifies that the remove verb takes the rules out with the driver: the normalizer of a host that added the driver and removed it again hands out the text of a host that never added it, for the device types of the removed platform (which no platform describes
	/// any more), for a device type that no platform describes, and for two device types of platforms of other families (one of a family of its own, one of no family), and both header comments are kept.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("juniper")]
	[InlineData("unknown_device")]
	[InlineData(ProbeDevices.OTHER_FAMILY)]
	[InlineData(ProbeDevices.NO_FAMILY)]
	public void Normalize_AfterTheDriverWasRemoved_GivesTheTextOfAHostThatNeverAddedIt(string deviceType)
	{
		// Arrange
		ConfigNormalizer never = NormalizerOf(null);
		ConfigNormalizer removed = NormalizerOf(static drivers => drivers.AddJuniperDriver().RemoveJuniperDriver());

		// Act
		string afterTheRemoval = removed.Normalize(BOTH_HEADERS, deviceType);

		// Assert
		Assert.Equal(never.Normalize(BOTH_HEADERS, deviceType), afterTheRemoval);
		Assert.Contains(COMMIT_HEADER, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(CHANGED_HEADER, afterTheRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rules are put back when the driver is added again after it was removed: the add verb puts the rules in force on every call, so the header comments are dropped again.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemovedAndAddedAgain_DropsTheHeaderCommentsAgain()
	{
		// Arrange
		ConfigNormalizer again = NormalizerOf(static drivers => drivers.AddJuniperDriver().RemoveJuniperDriver().AddJuniperDriver());

		// Act
		string normalized = again.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", normalized);
	}

	/// <summary>
	/// Verifies that the remove verb takes out the two rules of the package and nothing else: a rule of the host for the same family, with another pattern, and the built-in patterns stay in force, while the header comments of the package come back. The removed
	/// platform resolves to every family, so the rule of the host and the built-in uptime pattern reach its device type.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemoved_KeepsTheRuleOfTheHostAndTheBuiltInPatterns()
	{
		// Arrange
		FamilyVolatileLineRule hostRule = new(ConfigFamilyId.FromName("junos"), @"^# custom \d+$", "A line of the host.");
		const string INPUT = "hostname r1\n# custom 5\n# uptime 12 days\n" + COMMIT_HEADER + "\nend";
		ConfigNormalizer normalizer = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddJuniperDriver())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(hostRule))
			.ConfigureDrivers(static drivers => drivers.RemoveJuniperDriver()));

		// Act
		string forTheRemovedPlatform = normalizer.Normalize(INPUT, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("hostname r1\n" + COMMIT_HEADER + "\nend", forTheRemovedPlatform);
		Assert.Equal("hostname r1\n# custom 5\n" + COMMIT_HEADER + "\nend", forAnotherFamily);
	}

	/// <summary>
	/// Verifies that the rules of the package are not built-in rules: a host that added the driver and then took the built-in volatile-line rules out still drops the header comments of a Junos configuration, while the built-in rules are gone (the line that the
	/// built-in uptime pattern drops is kept, for a device type of another family as for the platform).
	/// </summary>
	[Fact]
	public void Normalize_AfterTheBuiltInRulesWereRemoved_StillDropsTheHeaderCommentsOfAJunosConfig()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOfHost(static builder => builder
			.ConfigureDrivers(static drivers => drivers.AddJuniperDriver())
			.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

		// Act
		string forJunos = normalizer.Normalize(BOTH_HEADERS_WITH_AN_UPTIME_LINE, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(BOTH_HEADERS_WITH_AN_UPTIME_LINE, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("version 21.4R3;\n# uptime 12 days\nsystem {\n}", forJunos);
		Assert.Equal(BOTH_HEADERS_WITH_AN_UPTIME_LINE, forAnotherFamily);
	}

	/// <summary>
	/// Documents a limitation of the removal: the remove verb of the drivers scope takes out the driver and not the two rules of the package, so for the device type of the removed platform, which now resolves to every family, the header comments are still dropped as
	/// before the call, and both family rules are still in force in the feature log. A host that wants the rules withdrawn with the driver calls <see cref="JuniperDriverExtensions.RemoveJuniperDriver"/>, which the other tests of this class cover.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveJuniperDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddJuniperDriver());
		ConfigNormalizer coreRemoved = NormalizerOf(static drivers => drivers.AddJuniperDriver().Remove(HOST_OWNER, DEVICE_TYPE));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddJuniperDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Act
		string afterTheCoreRemove = coreRemoved.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(BOTH_HEADERS, DEVICE_TYPE), afterTheCoreRemove);
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", afterTheCoreRemove);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
	}

	/// <summary>
	/// Documents the same limitation for the group verb of the drivers scope: <c>RemoveGroup</c> takes the driver out by the name of its group and not the two rules of the package, so for the device type of the removed platform, which now
	/// resolves to every family, the header comments are dropped as they were before the call, and both family rules are still in force in the feature log. <see cref="JuniperDriverExtensions.RemoveJuniperDriver"/> withdraws them.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveGroupOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveJuniperDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddJuniperDriver());
		ConfigNormalizer groupRemoved = NormalizerOf(static drivers => drivers.AddJuniperDriver().RemoveGroup(HOST_OWNER, "Juniper"));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddJuniperDriver().RemoveGroup(HOST_OWNER, "Juniper"));

		// Act
		string afterTheCoreRemoveGroup = groupRemoved.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(BOTH_HEADERS, DEVICE_TYPE), afterTheCoreRemoveGroup);
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", afterTheCoreRemoveGroup);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddJuniperDriver().RemoveGroup(HOST_OWNER, "Juniper")).GetPortStateProfile(DEVICE_TYPE));
	}
}
