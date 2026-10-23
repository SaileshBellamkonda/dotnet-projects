// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the built-in volatile-line rules as a default group: <c>AddNetTiller</c> puts the group in force once and the catalog lists it, <c>RemoveBuiltInVolatileLineRules</c> and <c>RemoveDefaults</c> take it out, the
/// hash of every configuration is what it always was while the group is in force, and a later <c>AddNetTiller</c> never brings a removed group back.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BuiltInVolatileLineRulesGroupTests : IDisposable
{
	private const string GROUP_KEY = "built-in.volatile-line";

	private const string OTHER_GROUP_KEY = "built-in.redaction";

	// A line no built-in pattern drops for any family, so that a change of the hash can only come from the rule of the host.
	private const string STAMP_PATTERN = @"^! rotating-stamp \d+$";

	private const string STAMP_LINE = "! rotating-stamp 1001";

	// The one line the built-in patterns drop, for every device type: the uptime comment that a device prints inside the configuration.
	private const string BUILT_IN_LINE = "! System uptime is 3 weeks, 1 day";

	private const string CONFIGURATION = "!\nhostname edge-sw1\n" + BUILT_IN_LINE + "\n!\nend";

	// A device type that no driver of the container names: it resolves to the family that applies every family, which is where the shared built-in patterns apply.
	private const string DEVICE_TYPE = "lab_device";

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static INetTillerBuilder Add(IServiceCollection services, string? serviceKey = null) =>
		services.AddNetTiller(static options => options.Host = "device.example.com", serviceKey);

	private static FeatureRecord GroupRecord(string key) => new(FeatureSeams.CONFIG_RULE, key, FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE);

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static List<FeatureRecord> RuleRecords(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE)];

	#region The default group

	/// <summary>
	/// Verifies that the first <c>AddNetTiller</c> puts the group in force for the whole container under the owner of the core, and that it is listed next to the group of the redaction rules and writes no finding.
	/// </summary>
	[Fact]
	public void AddNetTiller_OnAnEmptyCollection_ListsTheVolatileLineGroupInTheCatalog()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = Add(services);
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Contains(GroupRecord(GROUP_KEY), RuleRecords(provider));
		Assert.Contains(GroupRecord(OTHER_GROUP_KEY), RuleRecords(provider));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
	}

	/// <summary>
	/// Verifies that a second <c>AddNetTiller</c>, for the default domain or for a keyed one, lists the group once: the group belongs to the container.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledTwiceAndForAKeyedDomain_ListsTheGroupOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = Add(services);
		_ = Add(services);
		_ = Add(services, "lab");
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Single(provider.GetRequiredService<FeatureCatalog>().History, static record => record.Seam == FeatureSeams.CONFIG_RULE && record.Key == GROUP_KEY);
	}

	/// <summary>
	/// Verifies, over the text of a router that prints a volatile line, that the normalizer of a container with the group in force hashes exactly as the normalizer of another container with the defaults does.
	/// </summary>
	[Fact]
	public void GetRequiredService_WithTheGroupInForce_NormalizesAsTheNormalizerOfAnotherContainerDoes()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services);
		ServiceProvider provider = Build(services);

		// Act
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		Assert.Equal(HostNormalizer.Instance.Normalize(CONFIGURATION, DEVICE_TYPE), normalizer.Normalize(CONFIGURATION, DEVICE_TYPE));
		Assert.Equal(ConfigHash.ComputeNormalized(CONFIGURATION, DEVICE_TYPE, HostNormalizer.Instance), ConfigHash.ComputeNormalized(CONFIGURATION, DEVICE_TYPE, normalizer));
		Assert.True(normalizer.IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
		Assert.DoesNotContain(BUILT_IN_LINE, normalizer.Normalize(CONFIGURATION, DEVICE_TYPE), StringComparison.Ordinal);
	}

	#endregion

	#region RemoveBuiltInVolatileLineRules

	/// <summary>
	/// Verifies that removing the group leaves only the rules of the host: a line the built-in patterns knew is kept, a line of a rule of the host is still dropped, the hash of the text changes and the catalog no longer lists the group.
	/// </summary>
	[Fact]
	public void RemoveBuiltInVolatileLineRules_AfterTheDefaults_LeavesOnlyTheRulesOfTheHost()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).ConfigureConfigRules(static rules => rules
			.AddVolatileLineRule(new VolatileLineRule(STAMP_PATTERN))
			.RemoveBuiltInVolatileLineRules());
		ServiceProvider provider = Build(services);

		// Act
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		Assert.False(normalizer.IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
		Assert.False(normalizer.IsVolatileLine(BUILT_IN_LINE));
		Assert.True(normalizer.IsVolatileLine(STAMP_LINE, DEVICE_TYPE));
		Assert.Contains(BUILT_IN_LINE, normalizer.Normalize(CONFIGURATION, DEVICE_TYPE), StringComparison.Ordinal);
		Assert.NotEqual(ConfigHash.ComputeNormalized(CONFIGURATION, DEVICE_TYPE, HostNormalizer.Instance), ConfigHash.ComputeNormalized(CONFIGURATION, DEVICE_TYPE, normalizer));
		Assert.DoesNotContain(RuleRecords(provider), static record => record.Key == GROUP_KEY);
		Assert.Contains(GroupRecord(OTHER_GROUP_KEY), RuleRecords(provider));
	}

	/// <summary>
	/// Verifies that the removal changes the hash of the one normalizer of the container and nothing outside it: the normalizer of another container keeps its patterns.
	/// </summary>
	[Fact]
	public void RemoveBuiltInVolatileLineRules_AfterTheDefaults_LeavesTheNormalizerOfAnotherContainerAlone()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules());

		// Act
		_ = Build(services);

		// Assert
		Assert.True(HostNormalizer.Instance.IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
		Assert.DoesNotContain(BUILT_IN_LINE, HostNormalizer.Instance.Normalize(CONFIGURATION, DEVICE_TYPE), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that removing the group again is information and not a problem, and changes nothing.
	/// </summary>
	[Fact]
	public void RemoveBuiltInVolatileLineRules_Twice_ReportsInformationTheSecondTime()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules().RemoveBuiltInVolatileLineRules());

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.CONFIG_RULE, GROUP_KEY, null, FeatureSeverity.Information, FeatureOperations.NOTHING_TO_REMOVE, FeatureOwners.CORE), finding);
		Assert.Single(provider.GetRequiredService<FeatureCatalog>().History, static record => record.Key == GROUP_KEY && record.Action == FeatureAction.Removed);
		Assert.False(provider.GetRequiredService<ConfigNormalizer>().IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
	}

	/// <summary>
	/// Verifies that the removal from the builder of a keyed credential domain takes effect for the whole container and says so: the rules are shared by every domain.
	/// </summary>
	[Fact]
	public void RemoveBuiltInVolatileLineRules_FromAKeyedBuilder_AppliesToEveryDomainAndSaysSo()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services);
		_ = Add(services, "lab").ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules());

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.CONFIG_RULE, GROUP_KEY, "lab", FeatureSeverity.Information, FeatureOperations.APPLIES_TO_EVERY_DOMAIN, FeatureOwners.CORE), finding);
		Assert.False(provider.GetRequiredService<ConfigNormalizer>().IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
	}

	#endregion

	#region AddBuiltInVolatileLineRules

	/// <summary>
	/// Verifies that adding the group back after a removal restores the built-in patterns, so the hash is the default hash again, and lists the group in the catalog.
	/// </summary>
	[Fact]
	public void AddBuiltInVolatileLineRules_AfterARemoval_RestoresTheBuiltInPatterns()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules().AddBuiltInVolatileLineRules());
		ServiceProvider provider = Build(services);

		// Act
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		Assert.True(normalizer.IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
		Assert.Equal(HostNormalizer.Instance.Normalize(CONFIGURATION, DEVICE_TYPE), normalizer.Normalize(CONFIGURATION, DEVICE_TYPE));
		Assert.Contains(GroupRecord(GROUP_KEY), RuleRecords(provider));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
	}

	/// <summary>
	/// Verifies that adding the group while it is in force changes nothing: no second record, no finding.
	/// </summary>
	[Fact]
	public void AddBuiltInVolatileLineRules_WhileInForce_ChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).ConfigureConfigRules(static rules => rules.AddBuiltInVolatileLineRules());

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Single(provider.GetRequiredService<FeatureCatalog>().History, static record => record.Key == GROUP_KEY);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.True(provider.GetRequiredService<ConfigNormalizer>().IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
	}

	#endregion

	#region RemoveDefaults and the latch

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> takes the group out and leaves the group of the redaction rules in force, without a finding.
	/// </summary>
	[Fact]
	public void RemoveDefaults_AfterTheDefaults_RemovesTheVolatileLineGroupAndKeepsTheRedactionGroup()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).RemoveDefaults();
		ServiceProvider provider = Build(services);

		// Act
		List<FeatureRecord> records = RuleRecords(provider);

		// Assert
		Assert.DoesNotContain(records, static record => record.Key == GROUP_KEY);
		Assert.Contains(GroupRecord(OTHER_GROUP_KEY), records);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.False(provider.GetRequiredService<ConfigNormalizer>().IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
	}

	/// <summary>
	/// Verifies that a second <c>AddNetTiller</c>, the call the step layers make themselves, does not bring the group back after <c>RemoveDefaults</c>.
	/// </summary>
	[Fact]
	public void AddNetTiller_AfterRemoveDefaults_DoesNotAddTheGroupAgain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).RemoveDefaults();
		_ = Add(services);

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.DoesNotContain(RuleRecords(provider), static record => record.Key == GROUP_KEY);
		Assert.False(provider.GetRequiredService<ConfigNormalizer>().IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
	}

	/// <summary>
	/// Verifies that a second <c>AddNetTiller</c> does not bring the group back after its own verb removed it.
	/// </summary>
	[Fact]
	public void AddNetTiller_AfterTheRemoveVerb_DoesNotAddTheGroupAgain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules());
		_ = Add(services, "lab");

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.DoesNotContain(RuleRecords(provider), static record => record.Key == GROUP_KEY);
		Assert.False(provider.GetRequiredService<ConfigNormalizer>().IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> after the group was removed with its own verb reports information, as a remove verb does, and removes nothing else.
	/// </summary>
	[Fact]
	public void RemoveDefaults_AfterTheGroupWasRemoved_ReportsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()).RemoveDefaults();

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureOperations.NOTHING_TO_REMOVE, finding.Text);
		Assert.Contains(GroupRecord(OTHER_GROUP_KEY), RuleRecords(provider));
	}

	/// <summary>
	/// Verifies that a verb of the host that is called after the defaults wins, whichever package called <c>AddNetTiller</c> first: a host that adds the group back after <c>RemoveDefaults</c> has it.
	/// </summary>
	[Fact]
	public void AddBuiltInVolatileLineRules_AfterRemoveDefaults_PutsTheGroupBack()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Add(services).RemoveDefaults().ConfigureConfigRules(static rules => rules.AddBuiltInVolatileLineRules());
		_ = Add(services);

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Contains(GroupRecord(GROUP_KEY), RuleRecords(provider));
		Assert.True(provider.GetRequiredService<ConfigNormalizer>().IsVolatileLine(BUILT_IN_LINE, DEVICE_TYPE));
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that each verb of the volatile-line group refuses a missing builder with the name of the parameter.
	/// </summary>
	/// <param name="remove">Whether to call the remove verb.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Verbs_WithoutABuilder_Throw(bool remove)
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => remove ? ConfigBuilderExtensions.RemoveBuiltInVolatileLineRules(null!) : ConfigBuilderExtensions.AddBuiltInVolatileLineRules(null!));

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}

	/// <summary>
	/// Verifies that each verb returns the builder it was called on, for chaining.
	/// </summary>
	[Fact]
	public void Verbs_ReturnTheBuilderTheyWereCalledOn()
	{
		// Arrange
		ServiceCollection services = new();
		IConfigRulesBuilder? scope = null;
		_ = Add(services).ConfigureConfigRules(rules => scope = rules);

		// Act
		IConfigRulesBuilder opened = scope!;
		IConfigRulesBuilder removed = opened.RemoveBuiltInVolatileLineRules();
		IConfigRulesBuilder added = opened.AddBuiltInVolatileLineRules();

		// Assert
		Assert.Same(opened, removed);
		Assert.Same(opened, added);
	}

	#endregion
}
