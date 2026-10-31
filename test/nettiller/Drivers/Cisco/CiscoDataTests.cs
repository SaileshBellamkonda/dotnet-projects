// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the data that travels with the Cisco drivers: the descriptions of the four platforms (names, aliases, config family, logins, dialog login, file-transfer platform), the four config families with the sixteen rules that drop the lines a Cisco device prints with the
/// time it changed, the size it holds or a marker that flips with unsaved edits, the three switches that send device type names to a family, and the fact that each of them is in force exactly when the verbs of the package say it is, with the limits of the removal.
/// </summary>
/// <remarks>
/// <para>
/// Every expectation is a fixed literal. The family of a device type is read through what the normalizer of the container does with one probe line of each family (the set of probe lines that it drops names the family the device type resolves to, and every probe line
/// that is dropped means the family that stands for every family), so no internal of the core is read. The rows of the rule matrix are device-type-independent lines with the device types that drop them; they pin the family a rule belongs to and the shape that it takes,
/// and complement the rows of the pattern tests of the package, which hold the look-alikes line by line. The device that the tests play does not exist: the normalizer is made by a container that holds the drivers the row names.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoDataTests
{
	private const string IOS_PROBE = "ntp clock-period 17179869";

	private const string IOS_XR_PROBE = "!! Last configuration change at 10:20:30 UTC Mon Jan 01 2024 by admin";

	private const string NXOS_PROBE = "!Running configuration last done at: Mon Jan  1 10:20:30 2024";

	private const string ASA_PROBE = "Cryptochecksum:7a4d9b1c8c1e2f3d5b6a7c8d9e0f1a2b";

	private const string IOS_TYPES = "cisco_ios,cisco_xe,cisco_ioswlc,cisco_ios_lab,cisco_xe_lab,cisco_iosxr";

	private const string ALL_TYPES = "acme_os";

	private const string HOST_OWNER = "Acme.Host";

	// One probe line of each family, in the order in which the resolution rows name the families: the three Cisco families that a rule of the package drops, and the ASA.
	private static readonly (string Family, string Line)[] _probes =
	[
		("ios", IOS_PROBE),
		("iosxr", IOS_XR_PROBE),
		("nxos", NXOS_PROBE),
		("asa", ASA_PROBE),
	];

	// The device types that every row of the rule matrix is judged for.
	private static readonly string[] _matrixTypes =
	[
		"cisco_ios",
		"cisco_xe",
		"cisco_ioswlc",
		"cisco_ios_lab",
		"cisco_xe_lab",
		"cisco_iosxr",
		"cisco_xr",
		"cisco_nxos",
		"cisco_asa",
		"cisco_ftd",
		"acme_os",
	];

	// The sixteen rules in the order of the list: the family and the pattern.
	private static readonly (string Family, string Pattern)[] _rules =
	[
		("ios", @"(?i)^\s*Building configuration\.\.\.\s*$"),
		("iosxr", @"(?i)^\s*Building configuration\.\.\.\s*$"),
		("ios", @"(?i)^\s*Current configuration\s*:\s*\d+\s+bytes\s*$"),
		("ios", @"(?i)^\s*Using \d+ out of \d+ bytes\b.*$"),
		("ios", @"(?i)^\s*! (?:Last configuration change at \d{2}:\d{2}:\d{2} \S{1,16} (?:Mon|Tue|Wed|Thu|Fri|Sat|Sun) (?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec) {1,3}\d{1,2} \d{4}(?: by \S{1,64})?|No configuration change since last restart)\s*$"),
		("iosxr", @"(?i)^\s*!! Last configuration change at (?:\d{2}:\d{2}:\d{2} \S{1,16} (?:Mon|Tue|Wed|Thu|Fri|Sat|Sun) (?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|June?|July?|Aug(?:ust)?|Sep(?:tember)?|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?) \d{2} \d{4}|(?:Mon|Tue|Wed|Thu|Fri|Sat|Sun) (?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|June?|July?|Aug(?:ust)?|Sep(?:tember)?|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?) {1,2}\d{1,2} \d{2}:\d{2}:\d{2} \d{4}) by \S{1,64}\s*$"),
		("ios", @"(?i)^\s*!\s*NVRAM config last updated at\b.*$"),
		("ios", @"(?i)^\s*ntp clock-period \d+\s*$"),
		("iosxr", @"(?i)^\s*(?:Mon|Tue|Wed|Thu|Fri|Sat|Sun) (?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec) +\d{1,2} \d{2}:\d{2}:\d{2}(?:\.\d+)? \S+\s*$"),
		("nxos", @"(?i)^\s*!Command:.*$"),
		("nxos", @"(?i)^\s*!Time:.*$"),
		("nxos", @"(?i)^\s*!Running configuration last done at:.*$"),
		("nxos", @"(?i)^\s*!Startup config saved at:.*$"),
		("asa", @"(?i)^\s*: Saved\s*$"),
		("asa", @"(?i)^\s*: Written by\b.*$"),
		("asa", @"(?i)^\s*Cryptochecksum:[0-9a-f]+\s*$"),
	];

	// The resolution of a device type on a host: the host, the device type and the probe lines that the normalizer of the host drops for it, as the names of their families. A host is named by what it called: "all" is AddCiscoDrivers, "all-minus-x" is AddCiscoDrivers
	// and the remove verb of one driver, "all-minus-all" is AddCiscoDrivers and RemoveCiscoDrivers, "all-core-remove-asa" and "all-core-remove-group" are AddCiscoDrivers and the verb of the drivers scope of NetTiller.Core that removes a driver by key or by group,
	// "ios", "xr", "nxos" and "asa" are one add verb, and "all-minus-all-xr-again" is the removal of all four followed by the add of IOS XR.
	private static readonly (string Host, string? DeviceType, string Dropped)[] _resolutions =
	[
		("all", "cisco_ios", "ios"),
		("all", "cisco_xe", "ios"),
		("all", "cisco_ioswlc", "ios"),
		("all", "cisco_xr", "iosxr"),
		("all", "cisco_nxos", "nxos"),
		("all", "cisco_asa", "asa"),
		("all", "cisco_ftd", "asa"),
		("all", "cisco_ios_lab", "ios"),
		("all", "cisco_xe_lab", "ios"),
		("all", "cisco_iosxr", "ios"),
		("all", "acme_os", "ios,iosxr,nxos,asa"),
		("all", "cisco_xr_lab", "ios,iosxr,nxos,asa"),
		("all", null, "ios,iosxr,nxos,asa"),
		("all-minus-all", "cisco_ios", ""),
		("all-minus-all", "cisco_xe", ""),
		("all-minus-all", "cisco_ioswlc", ""),
		("all-minus-all", "cisco_xr", ""),
		("all-minus-all", "cisco_nxos", ""),
		("all-minus-all", "cisco_asa", ""),
		("all-minus-all", "cisco_ftd", ""),
		("all-minus-all", "cisco_ios_lab", ""),
		("all-minus-all", "cisco_xe_lab", ""),
		("all-minus-all", "cisco_iosxr", ""),
		("all-minus-all", "acme_os", ""),
		("all-minus-all", "cisco_xr_lab", ""),
		("all-minus-all", null, ""),
		("all-minus-ios", "cisco_ios", ""),
		("all-minus-ios", "cisco_xr", "iosxr"),
		("all-minus-ios", "cisco_nxos", "nxos"),
		("all-minus-ios", "cisco_asa", "asa"),
		("all-minus-ios", "cisco_ftd", "asa"),
		("all-minus-ios", "acme_os", "iosxr,nxos,asa"),
		("all-minus-ios", null, "iosxr,nxos,asa"),
		("all-minus-xr", "cisco_ios", "ios"),
		("all-minus-xr", "cisco_xr", "ios,nxos,asa"),
		("all-minus-xr", "cisco_nxos", "nxos"),
		("all-minus-xr", "cisco_asa", "asa"),
		("all-minus-xr", "cisco_ftd", "asa"),
		("all-minus-xr", "acme_os", "ios,nxos,asa"),
		("all-minus-xr", null, "ios,nxos,asa"),
		("all-minus-nxos", "cisco_ios", "ios"),
		("all-minus-nxos", "cisco_xr", "iosxr"),
		("all-minus-nxos", "cisco_nxos", "ios,iosxr,asa"),
		("all-minus-nxos", "cisco_asa", "asa"),
		("all-minus-nxos", "cisco_ftd", "asa"),
		("all-minus-nxos", "acme_os", "ios,iosxr,asa"),
		("all-minus-nxos", null, "ios,iosxr,asa"),
		("all-minus-asa", "cisco_ios", "ios"),
		("all-minus-asa", "cisco_xr", "iosxr"),
		("all-minus-asa", "cisco_nxos", "nxos"),
		("all-minus-asa", "cisco_asa", "ios,iosxr,nxos"),
		("all-minus-asa", "cisco_ftd", ""),
		("all-minus-asa", "acme_os", "ios,iosxr,nxos"),
		("all-minus-asa", null, "ios,iosxr,nxos"),
		("all-core-remove-asa", "cisco_ios", "ios"),
		("all-core-remove-asa", "cisco_xr", "iosxr"),
		("all-core-remove-asa", "cisco_nxos", "nxos"),
		("all-core-remove-asa", "cisco_asa", "ios,iosxr,nxos,asa"),
		("all-core-remove-asa", "cisco_ftd", "asa"),
		("all-core-remove-asa", "acme_os", "ios,iosxr,nxos,asa"),
		("all-core-remove-group", "cisco_ios", "ios"),
		("all-core-remove-group", "cisco_xr", "ios,iosxr,nxos,asa"),
		("all-core-remove-group", "cisco_nxos", "ios,iosxr,nxos,asa"),
		("all-core-remove-group", "cisco_asa", "ios,iosxr,nxos,asa"),
		("all-core-remove-group", "cisco_ftd", "asa"),
		("all-core-remove-group", "acme_os", "ios,iosxr,nxos,asa"),
		("ios", "cisco_ios", "ios"),
		("ios", "cisco_ios_lab", "ios"),
		("ios", "cisco_xr", "ios"),
		("ios", "cisco_nxos", "ios"),
		("ios", "cisco_asa", "ios"),
		("ios", "cisco_ftd", "ios"),
		("ios", "acme_os", "ios"),
		("xr", "cisco_ios", "iosxr"),
		("xr", "cisco_ios_lab", "iosxr"),
		("xr", "cisco_xr", "iosxr"),
		("xr", "cisco_nxos", "iosxr"),
		("xr", "cisco_asa", "iosxr"),
		("xr", "cisco_ftd", "iosxr"),
		("xr", "acme_os", "iosxr"),
		("nxos", "cisco_ios", "nxos"),
		("nxos", "cisco_ios_lab", "nxos"),
		("nxos", "cisco_xr", "nxos"),
		("nxos", "cisco_nxos", "nxos"),
		("nxos", "cisco_asa", "nxos"),
		("nxos", "cisco_ftd", "nxos"),
		("nxos", "acme_os", "nxos"),
		("asa", "cisco_ios", "asa"),
		("asa", "cisco_ios_lab", "asa"),
		("asa", "cisco_xr", "asa"),
		("asa", "cisco_nxos", "asa"),
		("asa", "cisco_asa", "asa"),
		("asa", "cisco_ftd", "asa"),
		("asa", "acme_os", "asa"),
		("all-minus-all-xr-again", "cisco_xr", "iosxr"),
		("all-minus-all-xr-again", "cisco_ios", ""),
		("all-minus-all-xr-again", "cisco_ftd", ""),
		("all-minus-all-xr-again", "cisco_nxos", "iosxr"),
		("all-minus-all-xr-again", "acme_os", "iosxr"),
	];

	/// <summary>Gets the rows of the resolution table: the host, the device type and the probe lines that are dropped.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string?, string> ResolutionRows()
	{
		TheoryData<string, string?, string> rows = [];
		foreach ((string host, string? deviceType, string dropped) in _resolutions)
		{
			rows.Add(host, deviceType, dropped);
		}

		return rows;
	}

	/// <summary>
	/// Verifies the sixteen rules as data, with fixed literals: the config family and the pattern of each rule in the order of the list (IOS and IOS XR hold a rule with the same pattern, the one that drops the progress message), every pattern carries the inline option for
	/// letter case because a rule of a family is compiled without options, and the evidence of each rule is a sentence that says what the device prints.
	/// </summary>
	[Fact]
	public void Rules_OfThePackage_AreTheSixteenFamilyAndPatternPairsInTheOrderOfTheList()
	{
		// Act
		(string Family, string Pattern)[] actual = [.. CiscoConfigData.Rules.Select(static rule => (rule.Family.Name, rule.Pattern))];

		// Assert
		Assert.Equal(_rules, actual);
		Assert.Equal(16, CiscoConfigData.Rules.Count);
		Assert.All(CiscoConfigData.Rules, static rule =>
		{
			Assert.StartsWith("(?i)", rule.Pattern, StringComparison.Ordinal);
			Assert.False(string.IsNullOrWhiteSpace(rule.Evidence));
			Assert.EndsWith(".", rule.Evidence, StringComparison.Ordinal);
		});
		Assert.Equal(6, CiscoConfigData.Rules.Count(static rule => rule.Family.Name == "ios"));
		Assert.Equal(3, CiscoConfigData.Rules.Count(static rule => rule.Family.Name == "iosxr"));
		Assert.Equal(4, CiscoConfigData.Rules.Count(static rule => rule.Family.Name == "nxos"));
		Assert.Equal(3, CiscoConfigData.Rules.Count(static rule => rule.Family.Name == "asa"));
	}

	/// <summary>
	/// Verifies the four families with fixed literals: the names <c>ios</c>, <c>iosxr</c>, <c>nxos</c> and <c>asa</c>, each a family of its own that is neither the family that stands for every family nor another of the four, and each equal to the family that the core makes
	/// of the same name.
	/// </summary>
	[Fact]
	public void Families_OfThePackage_AreNamedAfterTheirPlatformsAndAreFourDistinctFamilies()
	{
		// Act
		ConfigFamilyId[] families = [CiscoConfigData.IosFamily, CiscoConfigData.IosXrFamily, CiscoConfigData.NxOsFamily, CiscoConfigData.AsaFamily];

		// Assert
		Assert.Equal(["ios", "iosxr", "nxos", "asa"], families.Select(static family => family.Name));
		Assert.Equal(4, families.Distinct().Count());
		Assert.DoesNotContain(ConfigFamilyId.All, families);
		Assert.Equal(ConfigFamilyId.FromName("ios"), CiscoConfigData.IosFamily);
		Assert.Equal(ConfigFamilyId.FromName("iosxr"), CiscoConfigData.IosXrFamily);
		Assert.Equal(ConfigFamilyId.FromName("nxos"), CiscoConfigData.NxOsFamily);
		Assert.Equal(ConfigFamilyId.FromName("asa"), CiscoConfigData.AsaFamily);
	}

	/// <summary>
	/// Verifies the description of each platform with fixed literals: the name, the aliases (only IOS has them), the config family that the platform belongs to (so a device type that names the platform is not of every family), the logins that the platform accepts (the login of
	/// the transport, and for all but the ASA the dialog in the session, so the ASA is reached over SSH only), whether it has a dialog login, and the file-transfer platform (only IOS has one).
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	/// <param name="name">The name of the platform.</param>
	/// <param name="aliases">The aliases, separated by commas; empty for none.</param>
	/// <param name="family">The name of the config family.</param>
	/// <param name="logins">The accepted login styles, separated by commas.</param>
	/// <param name="hasDialogLogin">Whether the description holds a dialog login.</param>
	/// <param name="fileTransferPlatform">The name of the command set of the file transfer, or <see langword="null"/>.</param>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios", "cisco_xe,cisco_ioswlc", "ios", "TransportAuthenticated,InBandDialog", true, "cisco_ios")]
	[InlineData("cisco_xr", "cisco_xr", "", "iosxr", "TransportAuthenticated,InBandDialog", true, null)]
	[InlineData("cisco_nxos", "cisco_nxos", "", "nxos", "TransportAuthenticated,InBandDialog", true, null)]
	[InlineData("cisco_asa", "cisco_asa", "", "asa", "TransportAuthenticated", false, null)]
	public void Descriptor_OfThePlatforms_HasTheNameTheAliasesTheFamilyTheLoginsAndTheFileTransferPlatform(string key, string name, string aliases, string family, string logins, bool hasDialogLogin, string? fileTransferPlatform)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(aliases);
		PlatformDescriptor platform = PlatformOf(key);

		// Assert
		Assert.Equal(name, platform.Name);
		Assert.Equal(aliases, string.Join(',', platform.Aliases));
		Assert.Equal(family, platform.ConfigFamily.Name);
		Assert.NotEqual(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal(logins, string.Join(',', platform.AcceptedLogins));
		Assert.Equal(hasDialogLogin, platform.DialogLogin is not null);
		Assert.Equal(fileTransferPlatform, platform.FileTransferPlatform);
	}

	/// <summary>
	/// Verifies that the aliases of IOS resolve to the very description of the platform that they stand for: the description is one object, whichever of the three keys is asked for.
	/// </summary>
	[Fact]
	public void Descriptor_OfTheAliasesOfIos_IsTheDescriptionOfThePlatform()
	{
		// Act
		PlatformDescriptor platform = PlatformOf("cisco_ios");

		// Assert
		Assert.Same(platform, PlatformOf("cisco_xe"));
		Assert.Same(platform, PlatformOf("cisco_ioswlc"));
	}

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

	private static string DroppedProbes(ConfigNormalizer normalizer, string? deviceType) =>
		string.Join(',', _probes.Where(probe => normalizer.Normalize($"hostname r1\n{probe.Line}\nend", deviceType) == "hostname r1\nend").Select(static probe => probe.Family));

	private static Action<IDriversBuilder>? HostOf(string host) => host switch
	{
		"all" => static drivers => drivers.AddCiscoDrivers(),
		"all-minus-ios" => static drivers => drivers.AddCiscoDrivers().RemoveCiscoIosDriver(),
		"all-minus-xr" => static drivers => drivers.AddCiscoDrivers().RemoveCiscoXrDriver(),
		"all-minus-nxos" => static drivers => drivers.AddCiscoDrivers().RemoveCiscoNxosDriver(),
		"all-minus-asa" => static drivers => drivers.AddCiscoDrivers().RemoveCiscoAsaDriver(),
		"all-minus-all" => static drivers => drivers.AddCiscoDrivers().RemoveCiscoDrivers(),
		"all-core-remove-asa" => static drivers => drivers.AddCiscoDrivers().RemoveDriver("cisco_asa"),
		"all-core-remove-group" => static drivers => drivers.AddCiscoDrivers().RemoveGroup("Cisco"),
		"ios" => static drivers => drivers.AddCiscoIosDriver(),
		"xr" => static drivers => drivers.AddCiscoXrDriver(),
		"nxos" => static drivers => drivers.AddCiscoNxosDriver(),
		"asa" => static drivers => drivers.AddCiscoAsaDriver(),
		"all-minus-all-xr-again" => static drivers => drivers.AddCiscoDrivers().RemoveCiscoDrivers().AddCiscoXrDriver(),
		_ => throw new ArgumentOutOfRangeException(nameof(host), host, "Unknown host."),
	};

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static PlatformDescriptor PlatformOf(string key)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddCiscoDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.True(provider.GetRequiredService<DeviceDriverRegistry>().TryGetPlatform(key, out PlatformDescriptor? platform));
		return platform;
	}

	private static ConfigNormalizer NormalizerOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	private static ConfigNormalizer NormalizerOfHost(Action<INetTillerBuilder> configure)
	{
		ServiceCollection services = new();
		configure(services.AddNetTiller());
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	private static CatalogView CatalogOf(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(configure);
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		return new CatalogView([.. catalog.History], [.. catalog.Effective]);
	}

	private sealed record CatalogView(IReadOnlyList<FeatureRecord> History, IReadOnlyList<FeatureRecord> Effective);
}
