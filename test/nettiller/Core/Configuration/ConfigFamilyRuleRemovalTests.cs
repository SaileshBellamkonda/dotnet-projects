// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the verb that takes a volatile-line rule of a config family out again (<see cref="ConfigBuilderExtensions.RemoveFamilyVolatileLineRule"/>): what the normalizer of the container does afterwards, what the feature log says, and what the verb
/// leaves alone (the other rule of the family, a rule of another family or pattern, the built-in patterns).
/// </summary>
/// <remarks>
/// The device type <c>probe_device</c> is switched to the family <c>probe_os</c> by every container of this class, so the rules of that family apply to it; a null device type resolves to the family that applies every family, and <c>side_device</c>
/// and <c>bare_device</c> are switched to families of their own (the family <c>side_os</c> and the family without patterns of its own) that the rules of <c>probe_os</c> never reach.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigFamilyRuleRemovalTests
{
	private const string TEXT = "hostname r1\nBuilding configuration...\nprobe-stamp 17\nprobe-counter 4\nend";

	private static readonly ConfigFamilyId _family = ConfigFamilyId.FromName("probe_os");

	private static readonly FamilyVolatileLineRule _stamp = new(_family, @"^probe-stamp \d+$", "A stamp that changes on every read.");

	private static readonly FamilyVolatileLineRule _counter = new(_family, @"^probe-counter \d+$", "A counter that changes on every read.");

	/// <summary>
	/// Verifies that a container that added the two rules of a family and took both out again hands out the text of a container that never added them, for a device type of the family, for one that applies every family, and for the device types
	/// of two other families; and that the rules did drop their lines while they were in force, so the equality is not an empty one.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="droppedWhileInForce">Whether the two lines of the rules are dropped while the rules are in force.</param>
	[Theory]
	[InlineData("probe_device", true)]
	[InlineData(null, true)]
	[InlineData("side_device", false)]
	[InlineData("bare_device", false)]
	public void RemoveFamilyVolatileLineRule_AfterTheAdd_GivesTheTextOfAContainerThatNeverAddedTheRules(string? deviceType, bool droppedWhileInForce)
	{
		// Arrange
		ConfigNormalizer never = NormalizerOf(static _ => { });
		ConfigNormalizer inForce = NormalizerOf(static rules => rules.AddFamilyVolatileLineRule(_stamp).AddFamilyVolatileLineRule(_counter));
		ConfigNormalizer removed = NormalizerOf(static rules => rules.AddFamilyVolatileLineRule(_stamp).AddFamilyVolatileLineRule(_counter).RemoveFamilyVolatileLineRule(_stamp).RemoveFamilyVolatileLineRule(_counter));

		// Act
		string whileInForce = inForce.Normalize(TEXT, deviceType);
		string afterTheRemoval = removed.Normalize(TEXT, deviceType);

		// Assert
		Assert.Equal(never.Normalize(TEXT, deviceType), afterTheRemoval);
		Assert.Equal(droppedWhileInForce, !string.Equals(whileInForce, afterTheRemoval, StringComparison.Ordinal));
		Assert.Contains("probe-stamp 17", afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains("probe-counter 4", afterTheRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the removal of one rule leaves the other rule of the family in force: the line of the removed rule comes back and the line of the other rule is still dropped.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatileLineRule_OfOneRuleOfTheFamily_LeavesTheOtherRuleInForce()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static rules => rules.AddFamilyVolatileLineRule(_stamp).AddFamilyVolatileLineRule(_counter).RemoveFamilyVolatileLineRule(_stamp));

		// Act
		string normalized = normalizer.Normalize(TEXT, "probe_device");

		// Assert
		Assert.Equal("hostname r1\nBuilding configuration...\nprobe-stamp 17\nend", normalized);
	}

	/// <summary>
	/// Verifies that the verb finds a rule by the key of its addition and by nothing else: a rule of another family with the same pattern and a rule of the same family with another pattern are not found, so the rule in force stays and each call is
	/// information about a rule that is not there.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatileLineRule_OfARuleOfAnotherFamilyOrAnotherPattern_LeavesTheRuleInForceAndRecordsInformation()
	{
		// Arrange
		FamilyVolatileLineRule otherFamily = new(ConfigFamilyId.FromName("other_os"), _stamp.Pattern);
		FamilyVolatileLineRule otherPattern = new(_family, @"^probe-stamp \d+ $");
		using ServiceProvider provider = HostOf(rules => rules.AddFamilyVolatileLineRule(_stamp).RemoveFamilyVolatileLineRule(otherFamily).RemoveFamilyVolatileLineRule(otherPattern));

		// Act
		string normalized = provider.GetRequiredService<ConfigNormalizer>().Normalize(TEXT, "probe_device");
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal("hostname r1\nBuilding configuration...\nprobe-counter 4\nend", normalized);
		Assert.Contains(catalog.Effective, static record => record.Key == ConfigBuilderExtensions.FamilyVolatileRuleKey(_stamp));
		Assert.Equal(2, catalog.Findings.Count);
		Assert.All(catalog.Findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		Assert.Contains(catalog.Findings, finding => finding.Key == ConfigBuilderExtensions.FamilyVolatileRuleKey(otherFamily));
		Assert.Contains(catalog.Findings, finding => finding.Key == ConfigBuilderExtensions.FamilyVolatileRuleKey(otherPattern));
	}

	/// <summary>
	/// Verifies that the verb cannot take the built-in pattern out: the one built-in pattern of the core, the uptime comment, belongs to the family that applies every family, which the verb refuses, so the call throws and the line that the
	/// built-in pattern drops is still dropped.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatileLineRule_OfThePatternOfTheBuiltInRule_IsRefusedAndLeavesTheBuiltInPattern()
	{
		// Arrange
		FamilyVolatileLineRule builtIn = new(ConfigFamilyId.All, @"^\s*[!#;]+\s*(?:system\s+)?up ?time\b.*$");
		IConfigRulesBuilder builder = OpenScope(new ServiceCollection());
		ConfigNormalizer normalizer = NormalizerOf(static _ => { });

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => builder.RemoveFamilyVolatileLineRule(builtIn));

		// Assert
		Assert.Equal("rule", refused.ParamName);
		Assert.True(normalizer.IsVolatileLine("! Uptime is 1 week, 2 days", "probe_device"));
		Assert.Equal("hostname r1\nend", normalizer.Normalize("hostname r1\n! Uptime is 1 week, 2 days\nend", "probe_device"));
	}

	/// <summary>
	/// Verifies that the removal of a rule that is not there is information and changes nothing: one finding of the severity information under the core owner on the configuration-rule seam, with the key that the addition of the rule would have used,
	/// and the effective items of the log are those of a container that made no call.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatileLineRule_OfARuleThatIsNotThere_RecordsInformationAndChangesNothing()
	{
		// Arrange
		using ServiceProvider untouched = HostOf(static _ => { });
		using ServiceProvider provider = HostOf(static rules => rules.RemoveFamilyVolatileLineRule(_stamp));

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.CONFIG_RULE, finding.Seam);
		Assert.Equal(ConfigBuilderExtensions.FamilyVolatileRuleKey(_stamp), finding.Key);
		Assert.Equal(FeatureOwners.CORE, finding.Owner);
		FeatureRecord[] expected = [.. untouched.GetRequiredService<FeatureCatalog>().Effective];
		FeatureRecord[] actual = [.. catalog.Effective];
		Assert.Equal(expected, actual);
		Assert.Equal("hostname r1\nend", provider.GetRequiredService<ConfigNormalizer>().Normalize("hostname r1\n! Uptime is 1 week, 2 days\nend", "probe_device"));
	}

	/// <summary>
	/// Verifies the feature log of an addition and a removal: the addition is recorded as added and the removal as removed, both under the core owner, on the configuration-rule seam, for the container and under the same key, and the rule is in no
	/// effective item afterwards.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatileLineRule_AfterTheAdd_RecordsTheRemovalUnderTheKeyOfTheAdd()
	{
		// Arrange
		string key = ConfigBuilderExtensions.FamilyVolatileRuleKey(_stamp);
		using ServiceProvider provider = HostOf(static rules => rules.AddFamilyVolatileLineRule(_stamp).RemoveFamilyVolatileLineRule(_stamp));

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureRecord[] history = [.. catalog.History.Where(static record => record.Key == ConfigBuilderExtensions.FamilyVolatileRuleKey(_stamp))];

		// Assert
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed], history.Select(static record => record.Action));
		Assert.All(history, record =>
		{
			Assert.Equal(FeatureOwners.CORE, record.Owner);
			Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam);
			Assert.Equal(FeatureScope.Container, record.Scope);
		});
		Assert.DoesNotContain(catalog.Effective, record => record.Key == key);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a rule that was added twice is one rule: the second addition changed nothing, so one removal takes it out, and the log holds no effective item for it.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatileLineRule_OfARuleThatWasAddedTwice_TakesTheOneRuleOut()
	{
		// Arrange
		using ServiceProvider provider = HostOf(static rules => rules.AddFamilyVolatileLineRule(_stamp).AddFamilyVolatileLineRule(_stamp).RemoveFamilyVolatileLineRule(_stamp));

		// Act
		string normalized = provider.GetRequiredService<ConfigNormalizer>().Normalize(TEXT, "probe_device");

		// Assert
		Assert.Contains("probe-stamp 17", normalized, StringComparison.Ordinal);
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Effective, static record => record.Key == ConfigBuilderExtensions.FamilyVolatileRuleKey(_stamp));
	}

	/// <summary>
	/// Verifies that a rule that was taken out can be added again: the addition after the removal puts the rule back in force, once, and the log holds one effective item for it.
	/// </summary>
	[Fact]
	public void AddFamilyVolatileLineRule_AfterTheRemoval_PutsTheRuleBackInForce()
	{
		// Arrange
		using ServiceProvider provider = HostOf(static rules => rules.AddFamilyVolatileLineRule(_stamp).RemoveFamilyVolatileLineRule(_stamp).AddFamilyVolatileLineRule(_stamp));

		// Act
		string normalized = provider.GetRequiredService<ConfigNormalizer>().Normalize(TEXT, "probe_device");

		// Assert
		Assert.DoesNotContain("probe-stamp", normalized, StringComparison.Ordinal);
		Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective, static record => record.Key == ConfigBuilderExtensions.FamilyVolatileRuleKey(_stamp));
	}

	/// <summary>
	/// Verifies that the verb checks its arguments before it does anything and names the argument that is wrong: a null builder, a null rule, and the family that applies every family, which could never have been added.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatileLineRule_WithAnArgumentThatIsWrong_ThrowsAndNamesTheArgument()
	{
		// Arrange
		ServiceCollection services = new();
		IConfigRulesBuilder builder = OpenScope(services);

		// Act
		ArgumentNullException noBuilder = Assert.Throws<ArgumentNullException>(static () => ConfigBuilderExtensions.RemoveFamilyVolatileLineRule(null!, _stamp));
		ArgumentNullException noRule = Assert.Throws<ArgumentNullException>(() => builder.RemoveFamilyVolatileLineRule(null!));
		ArgumentException everyFamily = Assert.Throws<ArgumentException>(() => builder.RemoveFamilyVolatileLineRule(new FamilyVolatileLineRule(ConfigFamilyId.All, _stamp.Pattern)));

		// Assert
		Assert.Equal("builder", noBuilder.ParamName);
		Assert.Equal("rule", noRule.ParamName);
		Assert.Equal("rule", everyFamily.ParamName);
		Assert.Contains(ConfigBuilderExtensions.ALL_FAMILY_RULE_MESSAGE, everyFamily.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the pattern of a rule is held to the checks of the addition that do not compile it: a null, empty or white-space pattern and one of more than 1024 characters are refused with the message of the addition and the argument name
	/// <c>rule</c>, and a pattern that only the backtracking engine can run is not refused, because the verb never compiles a pattern; it is information about a rule that is not there.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatileLineRule_WithAPattern_IsHeldToTheChecksOfTheAddWhichDoNotCompileIt()
	{
		// Arrange
		IConfigRulesBuilder builder = OpenScope(new ServiceCollection());
		string[] refused = [string.Empty, "   ", new string('a', 1025)];

		// Act
		ArgumentException[] added = [.. refused.Select(pattern => Assert.Throws<ArgumentException>(() => builder.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(_family, pattern))))];
		ArgumentException[] removed = [.. refused.Select(pattern => Assert.Throws<ArgumentException>(() => builder.RemoveFamilyVolatileLineRule(new FamilyVolatileLineRule(_family, pattern))))];
		ArgumentException nullPattern = Assert.Throws<ArgumentException>(() => builder.RemoveFamilyVolatileLineRule(new FamilyVolatileLineRule(_family, null!)));
		using ServiceProvider provider = HostOf(static rules => rules.RemoveFamilyVolatileLineRule(new FamilyVolatileLineRule(_family, @"(a)\1")));

		// Assert
		Assert.Equal(added.Select(static failure => failure.Message), removed.Select(static failure => failure.Message));
		Assert.All(removed, static failure => Assert.Equal("rule", failure.ParamName));
		Assert.Equal("rule", nullPattern.ParamName);
		Assert.Equal(FeatureSeverity.Information, Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings).Severity);
	}

	private static IConfigRulesBuilder OpenScope(ServiceCollection services)
	{
		IConfigRulesBuilder? scope = null;
		_ = services.AddNetTiller().ConfigureConfigRules(rules => scope = rules);
		return scope!;
	}

	private static ServiceProvider HostOf(Action<IConfigRulesBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller()
			.ConfigureConfigRules(static rules => _ = rules.AddConfigFamilyName("probe_device", _family).AddConfigFamilyName("side_device", ConfigFamilyId.FromName("side_os")).AddConfigFamilyName("bare_device", ConfigFamilyId.None))
			.ConfigureConfigRules(configure);
		return services.BuildServiceProvider();
	}

	private static ConfigNormalizer NormalizerOf(Action<IConfigRulesBuilder> configure)
	{
		using ServiceProvider provider = HostOf(configure);
		return provider.GetRequiredService<ConfigNormalizer>();
	}
}
