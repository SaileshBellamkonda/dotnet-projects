// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of how the verbs of the configuration contribution (<see cref="ConfigBuilderExtensions.AddConfigFamilyName"/>, <see cref="ConfigBuilderExtensions.AddConfigFamilyPrefix"/>,
/// <see cref="ConfigBuilderExtensions.AddFamilyVolatileLineRule"/> and <see cref="ConfigBuilderExtensions.AddStatefulSecretLineRule"/>) register what they are given: that the order of the calls is the order of the table, that
/// every distinct value is kept, that a name and a prefix with the same text are two switches, and that a value is trimmed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigContributionRegistrationTests
{
	private static readonly ConfigFamilyId _probe = ConfigFamilyId.FromName("probe_os");

	private static readonly ConfigFamilyId _other = ConfigFamilyId.FromName("other_os");

	private static string FamilyOf(IServiceCollection services, string deviceType) =>
		ConfigRuleRegistry.For(services).CreateFamilyTable(AllDrivers.Registry).Resolve(deviceType).Name;

	/// <summary>
	/// Verifies that of two prefixes that a device type starts with, the one that was added first decides, whichever of the two it is: the table is made in the order of the calls, not in the order of the lengths or the letters.
	/// </summary>
	[Fact]
	public void AddConfigFamilyPrefix_OfTwoPrefixesThatOverlap_TheFirstAddedDecidesInBothOrders()
	{
		// Arrange
		ServiceCollection longerFirst = new();
		ServiceCollection shorterFirst = new();
		_ = longerFirst.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddConfigFamilyPrefix("probe_x", _other).AddConfigFamilyPrefix("probe_", _probe));
		_ = shorterFirst.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddConfigFamilyPrefix("probe_", _probe).AddConfigFamilyPrefix("probe_x", _other));

		// Act
		string[] families =
		[
			FamilyOf(longerFirst, "probe_x_lab"),
			FamilyOf(longerFirst, "probe_y_lab"),
			FamilyOf(shorterFirst, "probe_x_lab"),
			FamilyOf(shorterFirst, "probe_y_lab"),
		];

		// Assert
		Assert.Equal(["other_os", "probe_os", "probe_os", "probe_os"], families);
	}

	/// <summary>
	/// Verifies that two names, two prefixes, two rules of a family and two stateful rules that are told apart by their values are all kept when they are added through the verbs to one container: each of the two takes effect.
	/// </summary>
	[Fact]
	public void Add_OfTwoDistinctValuesOfEveryKind_KeepsBoth()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules
			.AddConfigFamilyName("probe_a_device", _probe)
			.AddConfigFamilyName("probe_b_device", _other)
			.AddConfigFamilyPrefix("alpha_", _probe)
			.AddConfigFamilyPrefix("beta_", _other)
			.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(_probe, "^probe-one \\d+$"))
			.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(_probe, "^probe-two \\d+$"))
			.AddStatefulSecretLineRule(new StatefulSecretLineRule("rule-alpha", static () => new MaskingScan("alpha-line 1", "alpha-line <redacted>")))
			.AddStatefulSecretLineRule(new StatefulSecretLineRule("rule-beta", static () => new MaskingScan("beta-line 2", "<redacted> 2"))));
		using ServiceProvider provider = services.BuildServiceProvider();
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Act
		string[] families = [FamilyOf(services, "probe_a_device"), FamilyOf(services, "probe_b_device"), FamilyOf(services, "alpha_lab"), FamilyOf(services, "beta_lab")];
		string normalized = normalizer.Normalize("probe-one 1\nprobe-two 2\nkeep", "probe_a_device");
		string redacted = provider.GetRequiredService<ConfigRuleRegistry>().CreateRedaction().Redact("alpha-line 1\nbeta-line 2\nplain line", extraPatterns: null);

		// Assert
		Assert.Equal(["probe_os", "other_os", "probe_os", "other_os"], families);
		Assert.Equal("keep", normalized);
		Assert.Equal("alpha-line <redacted>\n<redacted> 2\nplain line", redacted);
	}

	/// <summary>
	/// Verifies that a name and a prefix with the same text are two switches that do not meet: whichever is added first, both are kept, the name decides for the device type that is exactly the text, the prefix for the device types
	/// that start with it, and no problem is recorded.
	/// </summary>
	/// <param name="nameFirst"><see langword="true"/> to add the switch of the name before the switch of the prefix.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Add_OfANameAndAPrefixWithTheSameText_KeepsBothAndRecordsNoProblem(bool nameFirst)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = nameFirst
			? builder.ConfigureConfigRules(static rules => rules.AddConfigFamilyName("probe_", _probe).AddConfigFamilyPrefix("probe_", _other))
			: builder.ConfigureConfigRules(static rules => rules.AddConfigFamilyPrefix("probe_", _other).AddConfigFamilyName("probe_", _probe));

		// Assert
		Assert.Empty(FeatureLog.For(services).OpenProblems);
		Assert.Equal("probe_os", FamilyOf(services, "probe_"));
		Assert.Equal("other_os", FamilyOf(services, "probe_device"));
	}

	/// <summary>
	/// Verifies that the value of a switch is trimmed of white space before it is kept: a padded name and a padded prefix are recorded without the padding, and the same value without it is the same switch.
	/// </summary>
	[Fact]
	public void AddConfigFamilySwitch_WithAPaddedValue_KeepsTheTrimmedValue()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller().ConfigureConfigRules(static rules => rules
			.AddConfigFamilyName(" probe_device ", _probe)
			.AddConfigFamilyPrefix(" probe_ ", _probe)
			.AddConfigFamilyName("probe_device", _probe)
			.AddConfigFamilyPrefix("probe_", _probe));

		// Assert
		KeyValuePair<string, ConfigFamilyId>[] names = [new("probe_device", _probe)];
		KeyValuePair<string, ConfigFamilyId>[] prefixes = [new("probe_", _probe)];
		Assert.Equal(names, [.. ConfigRuleRegistry.For(services).FamilyNames]);
		Assert.Equal(prefixes, [.. ConfigRuleRegistry.For(services).FamilyPrefixes]);
		Assert.Empty(FeatureLog.For(services).OpenProblems);
	}

	/// <summary>
	/// Verifies that two packages that switch the same device type name to different families are told by the order they were added in, in both orders: the first switch is kept, so the family follows the order, the same
	/// problem is recorded either way, and the validation of the options of NetTiller fails with its fixed text.
	/// </summary>
	/// <param name="probeFirst"><see langword="true"/> when the package that switches the name to the probe family is added before the other.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddConfigFamilyName_FromTwoPackagesThatDisagree_FollowsTheOrderAndRecordsTheProblemInBothOrders(bool probeFirst)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		ConfigFamilyId first = probeFirst ? _probe : _other;
		ConfigFamilyId second = probeFirst ? _other : _probe;

		// Act
		_ = builder.ConfigureConfigRules(rules => rules.AddConfigFamilyName("probe_device", first));
		_ = builder.ConfigureConfigRules(rules => rules.AddConfigFamilyName("PROBE_DEVICE", second));
		using ServiceProvider provider = services.BuildServiceProvider();
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(first.Name, FamilyOf(services, "probe_device"));
		FeatureFinding problem = Assert.Single(FeatureLog.For(services).OpenProblems);
		Assert.Equal("A device type name or a prefix of names was switched to a config family already, and this call names another family, so it changed nothing.", problem.Text);
		Assert.Contains("NetTiller feature problem on the seam 'config-rule' (key 'family-name.947aa7e3cc3c7a51'): A device type name or a prefix of names was switched to a config family already, and this call names another family, so it changed nothing.", failure.Failures);
	}

	private sealed class MaskingScan(string match, string masked) : IStatefulSecretLineScan
	{
		public void Observe(string line, int indent)
		{
		}

		public string Redact(string line, int indent) => string.Equals(line, match, StringComparison.Ordinal) ? masked : line;
	}
}
