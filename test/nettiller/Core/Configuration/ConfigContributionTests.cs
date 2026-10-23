// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the verbs with which a package contributes configuration data (<see cref="ConfigBuilderExtensions.AddConfigFamilyName"/>, <see cref="ConfigBuilderExtensions.AddConfigFamilyPrefix"/>,
/// <see cref="ConfigBuilderExtensions.AddFamilyVolatileLineRule"/> and <see cref="ConfigBuilderExtensions.AddStatefulSecretLineRule"/>): what each refuses, how a switch of another family is told, the order in which a table
/// resolves a device type, and where in the redaction a stateful rule runs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigContributionTests
{
	// A text with a line of the family probe_os and a line of the family other_os between two stable lines (each line is dropped by the rule of its family that the host adds), and what each family leaves of it.
	private const string MIXED_TEXT = "hostname r1\nprobe-stamp 17\nother-progress...\nend";

	private const string WITHOUT_BOTH_LINES = "hostname r1\nend";

	private const string WITHOUT_THE_PROBE_LINE = "hostname r1\nother-progress...\nend";

	private static readonly ConfigFamilyId _probe = ConfigFamilyId.FromName("probe_os");

	private static readonly ConfigFamilyId _other = ConfigFamilyId.FromName("other_os");

	private static readonly ConfigFamilyId _third = ConfigFamilyId.FromName("third_os");

	private static readonly FamilyVolatileLineRule _probeRule = new(_probe, @"^probe-stamp \d+$", "A stamp that changes on every read.");

	private static readonly FamilyVolatileLineRule _otherRule = new(_other, @"^other-progress\.\.\.$", "A progress message that belongs to the command.");

	private static ConfigRuleRegistry RegistryOf(IServiceCollection services) => ConfigRuleRegistry.For(services);

	private static string FamilyOf(IServiceCollection services, ServiceProvider provider, string deviceType) =>
		RegistryOf(services).CreateFamilyTable(provider.GetRequiredService<DeviceDriverRegistry>()).Resolve(deviceType).Name;

	// A platform of the test's own making, with the given configuration family.
	private static PlatformDescriptor ProbePlatform(string name, ConfigFamilyId family) =>
		Contracts.VendorDescriptors.Frr() with { Name = name, Aliases = [], TemplatePlatform = name, ConfigFamily = family };

	// A container with the platform probe_platform and the two family rules, and the switches that the caller adds.
	private static ServiceCollection HostWith(Func<IConfigRulesBuilder, IConfigRulesBuilder> switches)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller()
			.ConfigureDrivers(static drivers => drivers.AddDriver("probe_platform", static () => new DescriptorDriver(ProbePlatform("probe_platform", _probe))))
			.ConfigureConfigRules(rules => switches(rules.AddFamilyVolatileLineRule(_probeRule).AddFamilyVolatileLineRule(_otherRule)));
		return services;
	}

	#region Arguments

	/// <summary>
	/// Verifies that a rule without the delegate that makes its state is refused when it is added, by the name of its parameter, and not when the first text is redacted.
	/// </summary>
	[Fact]
	public void AddStatefulSecretLineRule_WithARuleWithoutItsDelegate_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentNullException noDelegate = Assert.Throws<ArgumentNullException>(() => builder.ConfigureConfigRules(static rules => rules.AddStatefulSecretLineRule(new StatefulSecretLineRule("probe-rule", null!))));

		// Assert
		Assert.Equal("rule", noDelegate.ParamName);
	}

	/// <summary>
	/// Verifies that a stateful rule whose name is empty, holds a character the feature grammar does not allow, or is longer than 64 characters is refused with fixed text.
	/// </summary>
	/// <param name="name">The name of the rule.</param>
	[Theory]
	[InlineData("")]
	[InlineData("has space")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public void AddStatefulSecretLineRule_WithAnInvalidName_Throws(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddStatefulSecretLineRule(new StatefulSecretLineRule(name, static () => new NoScan()))));

		// Assert
		Assert.Equal("rule", failure.ParamName);
		Assert.StartsWith("A stateful secret-line rule needs a name of 1 to 64 letters, digits, dots, hyphens or underscores.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a family rule for the family that applies to every device type is refused with fixed text.
	/// </summary>
	[Fact]
	public void AddFamilyVolatileLineRule_ForTheFamilyOfEveryDeviceType_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(static rules => rules.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(ConfigFamilyId.All, "^a$"))));

		// Assert
		Assert.Equal("rule", failure.ParamName);
		Assert.StartsWith("A family volatile-line rule needs a config family of its own.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a switch of a device type name or of a prefix whose value is empty or white space is refused with fixed text, by the name of its parameter.
	/// </summary>
	/// <param name="value">The value of the switch.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddConfigFamilySwitch_WithABlankValue_Throws(string value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(value);
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException name = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddConfigFamilyName(value, _probe)));
		ArgumentException prefix = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddConfigFamilyPrefix(value, _probe)));

		// Assert
		Assert.Equal("deviceType", name.ParamName);
		Assert.Equal("prefix", prefix.ParamName);
		Assert.StartsWith("A config family switch needs a device type name or a prefix, and the value is empty or white space.", name.Message, StringComparison.Ordinal);
		Assert.StartsWith("A config family switch needs a device type name or a prefix, and the value is empty or white space.", prefix.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a volatile-line rule of a family of its own is held to the same checks as every other volatile-line rule, each with its own fixed text and by the name of its parameter: a pattern that is white space, one of more
	/// than 1024 characters, one that is not a regular expression, and one that the linear-time engine cannot run (a lookbehind).
	/// </summary>
	/// <param name="pattern">The pattern of the rule.</param>
	/// <param name="messageStart">The start of the fixed text the refusal carries.</param>
	[Theory]
	[InlineData("   ", "A configuration rule needs a pattern, and the pattern is null, empty or white space.")]
	[InlineData(null, "A configuration rule needs a pattern, and the pattern is null, empty or white space.")]
	[InlineData("a[", "A configuration rule has a pattern that is not a valid regular expression.")]
	[InlineData("(?<=a)b", "A volatile-line rule has a pattern that the linear-time regular expression engine cannot run.")]
	public void AddFamilyVolatileLineRule_WithAPatternThatIsRefused_ThrowsWithTheTextOfTheCheck(string? pattern, string messageStart)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(messageStart);
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(_probe, pattern!))));

		// Assert
		Assert.Equal("rule", failure.ParamName);
		Assert.StartsWith(messageStart, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a pattern of more than 1024 characters is refused for a family of its own with the fixed text, and one of 1024 is not.
	/// </summary>
	[Fact]
	public void AddFamilyVolatileLineRule_WithAPatternOfMoreThanTheLimit_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();
		string longest = new('a', 1024);
		string tooLong = new('a', 1025);

		// Act
		_ = builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(_probe, longest)));
		ArgumentException failure = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(_probe, tooLong))));

		// Assert
		Assert.Equal("rule", failure.ParamName);
		Assert.StartsWith("A configuration rule has a pattern of more than 1024 characters.", failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Switches to the family of every device type

	/// <summary>
	/// Verifies that a switch of a device type name, and of a prefix, to the family that applies to every device type is accepted (a package that takes a platform over and wants it to get the patterns of every family says so):
	/// the device type resolves to that family ahead of the family of its platform, and receives exactly what a device type that nothing names receives, with the fixed texts below, and not only the rules of the one family it was switched away from.
	/// A container without the switches gives the platform its own family, and a name that no platform has the family that applies every family.
	/// </summary>
	[Fact]
	public void AddConfigFamilySwitch_ToTheFamilyOfEveryDeviceType_GivesTheDeviceTypeWhatAnUnrecognizedOneGets()
	{
		// Arrange
		ServiceCollection switched = HostWith(static rules => rules.AddConfigFamilyName("probe_platform", ConfigFamilyId.All).AddConfigFamilyPrefix("probe_lab_", ConfigFamilyId.All));
		ServiceCollection plain = HostWith(static rules => rules);
		using ServiceProvider switchedProvider = switched.BuildServiceProvider();
		using ServiceProvider plainProvider = plain.BuildServiceProvider();
		ConfigNormalizer switchedNormalizer = switchedProvider.GetRequiredService<ConfigNormalizer>();
		ConfigNormalizer plainNormalizer = plainProvider.GetRequiredService<ConfigNormalizer>();

		// Act
		string[] families =
		[
			FamilyOf(switched, switchedProvider, "probe_platform"),
			FamilyOf(switched, switchedProvider, "probe_lab_x"),
			FamilyOf(plain, plainProvider, "probe_platform"),
			FamilyOf(plain, plainProvider, "probe_lab_x"),
		];
		string[] normalized =
		[
			switchedNormalizer.Normalize(MIXED_TEXT, "probe_platform"),
			switchedNormalizer.Normalize(MIXED_TEXT, "probe_lab_x"),
			switchedNormalizer.Normalize(MIXED_TEXT, "something_new"),
			plainNormalizer.Normalize(MIXED_TEXT, "probe_platform"),
			plainNormalizer.Normalize(MIXED_TEXT, "probe_lab_x"),
		];

		// Assert
		Assert.Equal(["all", "all", "probe_os", "all"], families);
		Assert.Equal([WITHOUT_BOTH_LINES, WITHOUT_BOTH_LINES, WITHOUT_BOTH_LINES, WITHOUT_THE_PROBE_LINE, WITHOUT_BOTH_LINES], normalized);
		Assert.Empty(FeatureLog.For(switched).OpenProblems);
	}

	#endregion

	#region Switches of another family

	/// <summary>
	/// Verifies that a device type name or a prefix that was switched to a family and is switched to another family, whatever its letter case, keeps the first family and records a problem with fixed text, and that the same family again records none.
	/// </summary>
	[Fact]
	public void AddConfigFamilySwitch_ForAnotherFamilyThanTheFirst_KeepsTheFirstAndRecordsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();

		// Act
		_ = builder.ConfigureConfigRules(static rules => rules
			.AddConfigFamilyName("probe_device", _probe)
			.AddConfigFamilyName("PROBE_DEVICE", _probe)
			.AddConfigFamilyPrefix("probe_", _probe)
			.AddConfigFamilyPrefix("PROBE_", _probe));
		FeatureFinding[] sameFamily = [.. FeatureLog.For(services).OpenProblems];
		_ = builder.ConfigureConfigRules(static rules => rules
			.AddConfigFamilyName("PROBE_DEVICE", _other)
			.AddConfigFamilyPrefix("Probe_", _other));
		FeatureFinding[] problems = [.. FeatureLog.For(services).OpenProblems];

		// Assert
		Assert.Empty(sameFamily);
		Assert.Equal(2, problems.Length);
		Assert.All(problems, static problem => Assert.Equal("A device type name or a prefix of names was switched to a config family already, and this call names another family, so it changed nothing.", problem.Text));
		KeyValuePair<string, ConfigFamilyId>[] keptNames = [new("probe_device", _probe)];
		KeyValuePair<string, ConfigFamilyId>[] keptPrefixes = [new("probe_", _probe)];
		Assert.Equal(keptNames, [.. RegistryOf(services).FamilyNames]);
		Assert.Equal(keptPrefixes, [.. RegistryOf(services).FamilyPrefixes]);
	}

	#endregion

	#region The order of a table

	/// <summary>
	/// Verifies the order in which a table over a registry resolves a device type with the switches of a package: a name switch comes ahead of the platform, a platform comes ahead of a prefix switch, a prefix
	/// switch decides for a name that no platform has, and of two prefixes the first one added decides.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="expected">The name of the family it resolves to.</param>
	[Theory]
	[InlineData("lab_one_alias", "other_os")]
	[InlineData("lab_one", "other_os")]
	[InlineData("lab_two", "third_os")]
	[InlineData("lab_one_lab", "probe_os")]
	[InlineData("lab_unknown", "probe_os")]
	[InlineData("probe_a_device", "probe_os")]
	[InlineData("probe_b_device", "other_os")]
	[InlineData("something_new", "all")]
	public void Resolve_WithSwitches_FollowsTheOrderOfTheTable(string deviceType, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		ArgumentNullException.ThrowIfNull(expected);
		Dictionary<string, ConfigFamilyId> names = new(StringComparer.OrdinalIgnoreCase)
		{
			["lab_one_alias"] = _other,
			["lab_one"] = _other,
		};
		KeyValuePair<string, ConfigFamilyId>[] prefixes =
		[
			new("lab_t", _probe),
			new("lab_one_", _probe),
			new("lab_u", _probe),
			new("probe_a", _probe),
			new("probe_", _other),
		];
		PlatformDescriptor one = ProbePlatform("lab_one", _third);
		PlatformDescriptor two = ProbePlatform("lab_two", _third);
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("lab_one", () => new DescriptorDriver(one)).AddAlias("lab_one_alias", "lab_one").Add("lab_two", () => new DescriptorDriver(two)).Build();
		ConfigFamilyTable table = ConfigFamilyTable.For(registry, names, prefixes);

		// Act
		ConfigFamilyId family = table.Resolve(deviceType);

		// Assert
		Assert.Equal(expected, family.Name);
	}

	/// <summary>
	/// Verifies that a prefix switch matches ignoring the case of the device type and of the prefix: an upper-case device type under a lower-case prefix, and a lower-case one under an upper-case prefix, resolve to the family of the prefix.
	/// </summary>
	/// <param name="prefix">The prefix of the switch.</param>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("probe_", "PROBE_DEVICE")]
	[InlineData("PROBE_", "probe_device")]
	public void Resolve_WithAPrefixSwitch_IgnoresTheCaseOfTheDeviceTypeAndOfThePrefix(string prefix, string deviceType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(prefix);
		ArgumentNullException.ThrowIfNull(deviceType);
		KeyValuePair<string, ConfigFamilyId>[] prefixes = [new(prefix, _probe)];
		ConfigFamilyTable table = ConfigFamilyTable.For(AllDrivers.Registry, nameSwitches: null, prefixes);

		// Act
		ConfigFamilyId family = table.Resolve(deviceType);

		// Assert
		Assert.Equal("probe_os", family.Name);
	}

	#endregion

	#region Stateful redaction

	/// <summary>
	/// Verifies that the redactor makes one state for each rule for each call and shows each scanned line to it once, however many passes the line takes, and that a blank line is not shown.
	/// </summary>
	[Fact]
	public void Redact_WithAStatefulRule_BeginsOneScanForEachCallAndObservesEachLineOnce()
	{
		// Arrange
		List<RecordingScan> scans = [];
		StatefulSecretLineRule rule = new("probe-rule", () =>
		{
			RecordingScan scan = new();
			scans.Add(scan);
			return scan;
		});

		// Act
		string first = ConfigRedactor.RedactWith("first line\r\n\r\nsecond line", extras: [], [rule]);
		string second = ConfigRedactor.RedactWith("third line", extras: [], [rule]);

		// Assert
		Assert.Equal("first line\r\n\r\nsecond <redacted>", first);
		Assert.Equal("third line", second);
		Assert.Equal(2, scans.Count);
		Assert.Equal(["first line", "second line"], scans[0].Observed);
		Assert.Equal(["first line", "second line", "second <redacted>"], scans[0].Redacted);
		Assert.Equal(["third line"], scans[1].Observed);
		Assert.Equal(["third line"], scans[1].Redacted);
	}

	/// <summary>
	/// Verifies that a stateful rule sees a line after the built-in rules masked it and before a secret-line pattern of the host does, and that the pattern of the host still applies to the line afterwards.
	/// </summary>
	[Fact]
	public void Redact_WithAStatefulRule_AppliesItAfterTheBuiltInRulesAndBeforeTheExtraPatterns()
	{
		// Arrange
		RecordingScan scan = new();
		StatefulSecretLineRule rule = new("probe-rule", () => scan);

		// Act
		string redacted = ConfigRedactor.RedactWith("enable secret 5 hunter2\r\nmarker xyz", ConfigRedactor.CompileExtras([@"^marker\s+(?<secret>\S+)$"]), [rule]);

		// Assert
		Assert.Equal("enable secret 5 <redacted>\r\nmarker <redacted>", redacted);
		string[] seen = [.. scan.Redacted.Distinct(StringComparer.Ordinal)];
		Assert.Equal(["enable secret 5 <redacted>", "marker xyz", "marker <redacted>"], seen);
	}

	#endregion

	private sealed class NoScan : IStatefulSecretLineScan
	{
		public void Observe(string line, int indent)
		{
		}

		public string Redact(string line, int indent) => line;
	}

	private sealed class RecordingScan : IStatefulSecretLineScan
	{
		public List<string> Observed { get; } = [];

		public List<string> Redacted { get; } = [];

		public void Observe(string line, int indent) => Observed.Add(line);

		public string Redact(string line, int indent)
		{
			Redacted.Add(line);
			return line.StartsWith("second ", StringComparison.Ordinal) && !line.EndsWith(ConfigRedactor.MASK, StringComparison.Ordinal) ? "second " + ConfigRedactor.MASK : line;
		}
	}
}
