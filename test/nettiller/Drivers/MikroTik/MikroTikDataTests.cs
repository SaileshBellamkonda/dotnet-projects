// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// Tests of the data that travels with the MikroTik driver: the volatile header lines that a RouterOS export starts with and the normalizer drops, the port-state profile of the platform, and the fact that each of them is in force exactly when the verb that adds the
/// driver was called and is gone, or never was there, when it was not.
/// </summary>
/// <remarks>
/// <para>
/// Every row of the shape table is a device type, a line and whether the normalizer of a host that added the driver drops the line. All matching is case-insensitive over one whole line, trailing white space is trimmed before the rules run, and a line that is kept loses its trailing white space. The dates are synthetic.
/// A row that looks like it should be dropped but is kept records how strict the rule is today. The same table is run against a host that did not add the driver, which keeps every line, and against the normalizer that is made with its public constructor, which
/// knows no vendor data.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikDataTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string HOST_OWNER = "Acme.Host";

	private const string ISO_HEADER = "# 2026-10-31 06:25:31 by RouterOS 7.23.8";

	private const string SLASH_HEADER = "# jan/01/2030 00:00:00 by RouterOS 6.49";

	private const string BOTH_HEADERS = "hostname r1\n" + ISO_HEADER + "\n" + SLASH_HEADER + "\nend";

	private const string BOTH_HEADERS_WITH_AN_UPTIME_LINE = "hostname r1\n" + ISO_HEADER + "\n" + SLASH_HEADER + "\n# uptime 12 days\nend";

	private static readonly (string DeviceType, string Line, bool Dropped)[] _rows =
	[
		// routeros.date-iso: the whole header line of RouterOS 7: number sign, one space, date, time, the words by RouterOS and a version, nothing after it.
		("mikrotik_routeros", "# 2026-10-31 06:25:31 by RouterOS 7.23.8", true),
		("mikrotik_routeros", "# 2030-01-01 00:00:00 by RouterOS 7.10.1", true),
		("mikrotik_routeros", "# 2030-01-01 00:00:00 by RouterOS 7.16rc1  ", true),
		("MIKROTIK_ROUTEROS", "# 2026-10-31 06:25:31 by RouterOS 7.23.8", true),
		("mikrotik_routeros", "# 2030-01-01 00:00:00 BY ROUTEROS 7.10.1", true),
		("mikrotik_routeros", "# 2030-01-01 00:00:00", false),
		("mikrotik_routeros", "# 2030-01-01 maintenance window", false),
		("mikrotik_routeros", "# 2030-01-01 00:00:00 by RouterOS", false),
		("mikrotik_routeros", "# 2030-01-01 00:00:00 by RouterOS 7.10.1 and more", false),
		("mikrotik_routeros", "#2030-01-01 00:00:00 by RouterOS 7.10.1", false),
		("mikrotik_routeros", "#  2030-01-01 00:00:00 by RouterOS 7.10.1", false),
		("mikrotik_routeros", "# system id = XXXXXXXXXXX", false),
		("mikrotik_routeros", "# model = RB0000", false),
		(ProbeDevices.OTHER_FAMILY, "# 2026-10-31 06:25:31 by RouterOS 7.23.8", false),
		(ProbeDevices.NO_FAMILY, "# 2026-10-31 06:25:31 by RouterOS 7.23.8", false),

		// routeros.date-slash: the whole header line of RouterOS 6 as documented: number sign, one space, month name, day, year, time, the words by RouterOS and a version, nothing after it.
		("mikrotik_routeros", "# jan/01/2030 00:00:00 by RouterOS 6.49", true),
		("mikrotik_routeros", "# apr/02/1970 17:59:14 by RouterOS 6.22", true),
		("mikrotik_routeros", "# DEC/31/2029 23:59:59 by RouterOS 6.49.17", true),
		("mikrotik_routeros", "# jan/01/2030 00:00:00", false),
		("mikrotik_routeros", "# xyz/01/2030 00:00:00 by RouterOS 6.49", false),
		("mikrotik_routeros", "# jan/1/2030 00:00:00 by RouterOS 6.49", false),
		("mikrotik_routeros", "#jan/01/2030 00:00:00 by RouterOS 6.49", false),
		("mikrotik_routeros", "#  jan/01/2030 00:00:00 by RouterOS 6.49", false),
		("mikrotik_routeros", "# jan-01-2030 00:00:00 by RouterOS 6.49", false),
		("mikrotik_routeros", "# software id = DB0D-LK67", false),
		(ProbeDevices.OTHER_FAMILY, "# jan/01/2030 00:00:00 by RouterOS 6.49", false),
		(ProbeDevices.NO_FAMILY, "# jan/01/2030 00:00:00 by RouterOS 6.49", false),
	];

	/// <summary>Gets one row per line of the table: the device type, the line, and whether a host that added the driver drops it.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, bool> ShapeRows()
	{
		TheoryData<string, string, bool> rows = [];
		foreach ((string deviceType, string line, bool dropped) in _rows)
		{
			rows.Add(deviceType, line, dropped);
		}

		return rows;
	}

	/// <summary>Gets the rows of the table that a host that added the driver drops.</summary>
	/// <returns>The rows: the device type and the line.</returns>
	public static TheoryData<string, string> DroppedRows()
	{
		TheoryData<string, string> rows = [];
		foreach ((string deviceType, string line, bool dropped) in _rows)
		{
			if (dropped)
			{
				rows.Add(deviceType, line);
			}
		}

		return rows;
	}

	/// <summary>
	/// Verifies, for each line of the table, that the normalizer of a host that added the driver drops it or keeps it as the row says, with one ordinary line on either side that is never touched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(ShapeRows))]
	public void Normalize_OnAHostWithTheDriver_DropsOrKeepsTheHeaderLines(string deviceType, string line, bool dropped)
	{
		// Arrange
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = NormalizerOf(static drivers => drivers.AddMikroTikDriver()).Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : input, normalized);
	}

	/// <summary>
	/// Verifies, for each line that a host with the driver drops, that a host that did not add the driver keeps it: the rule comes with the verb of the package and with nothing else.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_OnAHostWithoutTheDriver_KeepsEveryHeaderLine(string deviceType, string line)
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
	public void Normalize_WithThePublicConstructor_KeepsEveryHeaderLine(string deviceType, string line)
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
	/// Verifies that the evidence of the two rules says where the line shape comes from: the capture for the year-month-day form, the documentation alone for the month/day/year form.
	/// </summary>
	[Fact]
	public void Rules_OfRouterOs_NameTheirEvidence()
	{
		// Act
		string? iso = MikroTikConfigData.IsoDateRule.Evidence;
		string? slash = MikroTikConfigData.SlashDateRule.Evidence;

		// Assert
		Assert.Contains("captured from a 7.23.8 export", iso, StringComparison.Ordinal);
		Assert.Contains("Documentation only", slash, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the remove verb takes the rules out with the driver: the normalizer of a host that added the driver and removed it again hands out the text of a host that never added it, for the device type of the removed platform (which no platform
	/// describes any more), for a device type that no platform describes, and for two device types of platforms of other families (one of a family of its own, one of no family), and both header lines are kept.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("mikrotik_routeros")]
	[InlineData("unknown_device")]
	[InlineData(ProbeDevices.OTHER_FAMILY)]
	[InlineData(ProbeDevices.NO_FAMILY)]
	public void Normalize_AfterTheDriverWasRemoved_GivesTheTextOfAHostThatNeverAddedIt(string deviceType)
	{
		// Arrange
		ConfigNormalizer never = NormalizerOf(null);
		ConfigNormalizer removed = NormalizerOf(static drivers => drivers.AddMikroTikDriver().RemoveMikroTikDriver());

		// Act
		string afterTheRemoval = removed.Normalize(BOTH_HEADERS, deviceType);

		// Assert
		Assert.Equal(never.Normalize(BOTH_HEADERS, deviceType), afterTheRemoval);
		Assert.Contains(ISO_HEADER, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(SLASH_HEADER, afterTheRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the feature log holds no rule of the package after the add and the remove verb: each of the two family rules was recorded as added and as removed, and none is an effective item, and the removal writes no finding.
	/// </summary>
	[Fact]
	public void RemoveMikroTikDriver_AfterTheAdd_LeavesNoFamilyRuleInTheFeatureLog()
	{
		// Act
		CatalogView catalog = CatalogOf(static drivers => drivers.AddMikroTikDriver().RemoveMikroTikDriver());
		FeatureRecord[] history = [.. catalog.History.Where(IsFamilyRule)];

		// Assert
		Assert.Equal(2, history.Count(static record => record.Action == FeatureAction.Added));
		Assert.Equal(2, history.Count(static record => record.Action == FeatureAction.Removed));
		Assert.Equal(2, history.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.DoesNotContain(catalog.Effective, IsFamilyRule);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that the rules are put back when the driver is added again after it was removed: the add verb puts the rules in force on every call, so the header lines are dropped again.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemovedAndAddedAgain_DropsTheHeaderLinesAgain()
	{
		// Arrange
		ConfigNormalizer again = NormalizerOf(static drivers => drivers.AddMikroTikDriver().RemoveMikroTikDriver().AddMikroTikDriver());

		// Act
		string normalized = again.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal("hostname r1\nend", normalized);
	}

	/// <summary>
	/// Verifies that the remove verb takes out the two rules of the package and nothing else: a rule of the host for the same family, with another pattern, and the built-in patterns stay in force, while the header lines of the package come back. The
	/// removed platform resolves to every family, so the rule of the host and the built-in uptime pattern reach its device type.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemoved_KeepsTheRuleOfTheHostAndTheBuiltInPatterns()
	{
		// Arrange
		FamilyVolatileLineRule hostRule = new(MikroTikConfigData.Family, @"^# custom \d+$", "A line of the host.");
		const string INPUT = "hostname r1\n# custom 5\n# uptime 12 days\n" + ISO_HEADER + "\nend";
		ConfigNormalizer normalizer = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddMikroTikDriver())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(hostRule))
			.ConfigureDrivers(static drivers => drivers.RemoveMikroTikDriver()));

		// Act
		string forTheRemovedPlatform = normalizer.Normalize(INPUT, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("hostname r1\n" + ISO_HEADER + "\nend", forTheRemovedPlatform);
		Assert.Equal("hostname r1\n# custom 5\n" + ISO_HEADER + "\nend", forAnotherFamily);
	}

	/// <summary>
	/// Verifies that the rules of the package are not built-in rules: a host that added the driver and then took the built-in volatile-line rules out still drops the header lines of a RouterOS export, while the built-in rules are gone (the line that the
	/// built-in uptime pattern drops is kept, for a device type of another family as for the platform).
	/// </summary>
	[Fact]
	public void Normalize_AfterTheBuiltInRulesWereRemoved_StillDropsTheHeaderLinesOfARouterOs()
	{
		// Arrange
		const string INPUT = BOTH_HEADERS_WITH_AN_UPTIME_LINE;
		ConfigNormalizer normalizer = NormalizerOfHost(static builder => builder
			.ConfigureDrivers(static drivers => drivers.AddMikroTikDriver())
			.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

		// Act
		string forRouterOs = normalizer.Normalize(INPUT, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("hostname r1\n# uptime 12 days\nend", forRouterOs);
		Assert.Equal(INPUT, forAnotherFamily);
	}

	/// <summary>
	/// Documents a limitation of the removal: the remove verb of the drivers scope takes out the driver and not the two rules of the package, so for the device type of the removed platform, which now resolves to every family, the header lines are still dropped as
	/// before the call, and both family rules are still in force in the feature log. A host that wants the rules withdrawn with the driver calls <see cref="MikroTikDriverExtensions.RemoveMikroTikDriver"/>, which the other tests of this class cover.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveOfTheDriver_StillDropsTheHeaderLines_DocumentedLimitationUseRemoveMikroTikDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddMikroTikDriver());
		ConfigNormalizer coreRemoved = NormalizerOf(static drivers => drivers.AddMikroTikDriver().Remove(HOST_OWNER, DEVICE_TYPE));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddMikroTikDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Act
		string afterTheCoreRemove = coreRemoved.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(BOTH_HEADERS, DEVICE_TYPE), afterTheCoreRemove);
		Assert.Equal("hostname r1\nend", afterTheCoreRemove);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
	}

	/// <summary>
	/// Verifies that the port-state profile of the platform comes with the driver: a host that added the driver reads it from the registry, with the status command and the empty-reply rule that the Port/Down flow relies on, and a host that did not add the driver, or
	/// removed it again, has none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsInTheRegistryOfAHostThatAddedItAndOnlyThere()
	{
		// Act
		ResolvedPortStateProfile? added = RegistryOf(static drivers => drivers.AddMikroTikDriver()).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? never = RegistryOf(null).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? removed = RegistryOf(static drivers => drivers.AddMikroTikDriver().RemoveMikroTikDriver()).GetPortStateProfile(DEVICE_TYPE);

		// Assert
		Assert.NotNull(added);
		Assert.Equal("/interface print terse without-paging where name={interface}", added.Profile.StatusCommand);
		Assert.True(added.Profile.EmptyReplyIsNotFound);
		Assert.Equal(["/interface disable {interface}"], added.Profile.ShutdownCommands);
		Assert.Equal(["/interface enable {interface}"], added.Profile.NoShutdownCommands);
		Assert.False(added.CommitAfter);
		Assert.Null(never);
		Assert.Null(removed);
	}

	/// <summary>
	/// Verifies that the profile is part of the description of the platform and not an attachment of the verb: the description holds the entry under the key of the port-state profile, so a host that replaces the profile with the update verb of the profiles package
	/// finds one to replace.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsAnEntryOfTheDescriptionOfThePlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddMikroTikDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.True(platform!.Extensions.ContainsKey("port-state"));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		Assert.Equal("/interface print terse without-paging where name={interface}", profile.StatusCommand);
	}

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static ConfigNormalizer NormalizerOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.ConfigureDrivers(static drivers => drivers.AddProbeDevices());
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
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.ConfigureDrivers(static drivers => drivers.AddProbeDevices());
		configure(builder);
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	private static CatalogView CatalogOf(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(configure);
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		return new CatalogView([.. catalog.History], [.. catalog.Effective], [.. catalog.Findings]);
	}

	private sealed record CatalogView(IReadOnlyList<FeatureRecord> History, IReadOnlyList<FeatureRecord> Effective, IReadOnlyList<FeatureFinding> Findings);

	private static DeviceDriverRegistry RegistryOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}
}
