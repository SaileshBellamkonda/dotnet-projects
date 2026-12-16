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
public sealed partial class CiscoDataTests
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
