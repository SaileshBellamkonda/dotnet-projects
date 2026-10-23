// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the <see cref="ConfigNormalizer"/> that the container hands to the client: a normalizer with the built-in patterns only when no plugin added a volatile-line rule (so the hash of every configuration is the
/// one it always was), a normalizer over the plugin rules otherwise, the rules scoped by device type and shared by every credential domain, and the normalizer of the host when it registered one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigNormalizerInjectionTests : IDisposable
{
	// A line no built-in pattern drops for any family, so that a change of the hash can only come from the plugin rule.
	private const string STAMP_PATTERN = @"^! rotating-stamp \d+$";

	private const string STAMP_LINE_ONE = "! rotating-stamp 1001";

	private const string STAMP_LINE_TWO = "! rotating-stamp 2002";

	private const string UPTIME_CONFIGURATION = "!\nhostname edge-sw1\n! System uptime is 3 weeks, 1 day\n!\nend";

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Gets the names of the corpus samples, for theory data.</summary>
	public static TheoryData<string> CorpusNames => [.. ConfigRedactorCorpus.Names];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static string WithStamp(string text, string stamp) => text + "\n" + stamp;

	#region No plugin rule

	/// <summary>
	/// Verifies that the container hands out one normalizer with the built-in patterns only when no plugin added a rule: it normalizes a configuration like the normalizer of another container with the defaults and drops no line of a plugin.
	/// </summary>
	[Fact]
	public void GetRequiredService_WithoutPluginRules_IsOneNormalizerWithTheBuiltInPatternsOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		ServiceProvider provider = Build(services);

		// Act
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		Assert.Same(normalizer, provider.GetRequiredService<ConfigNormalizer>());
		Assert.Equal(HostNormalizer.Instance.Normalize(UPTIME_CONFIGURATION, "lab_device"), normalizer.Normalize(UPTIME_CONFIGURATION, "lab_device"));
		Assert.False(normalizer.IsVolatileLine(STAMP_LINE_ONE, "vendor_x"));
	}

	/// <summary>
	/// Verifies, over every text of the capture corpus and under its own device type, that the hash through the normalizer of a container without plugin rules is the hash through the normalizer of another container with the defaults, plain and keyed.
	/// </summary>
	/// <param name="name">The corpus sample; its name is the device type.</param>
	[Theory]
	[MemberData(nameof(CorpusNames))]
	public void HashOfTheCorpus_WithoutPluginRules_IsUnchanged(string name)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		ServiceProvider provider = Build(services);
		ConfigNormalizer injected = provider.GetRequiredService<ConfigNormalizer>();
		string text = ConfigRedactorCorpus.Get(name).Text;
		byte[] key = Encoding.ASCII.GetBytes("injection-test-key-0123456789abc");

		// Act
		string plain = ConfigHash.ComputeNormalized(text, name, injected);
		string keyed = ConfigHash.ComputeKeyedNormalized(text, key, name, injected);

		// Assert
		Assert.Equal(ConfigHash.ComputeNormalized(text, name, HostNormalizer.Instance), plain);
		Assert.Equal(ConfigHash.ComputeKeyedNormalized(text, key, name, HostNormalizer.Instance), keyed);
		Assert.Equal(HostNormalizer.Instance.Normalize(text, name), injected.Normalize(text, name));
	}

	/// <summary>
	/// Verifies that a secret-line rule alone changes nothing about the normalizer: it is no volatile-line rule, so the built-in patterns are all there is.
	/// </summary>
	[Fact]
	public void GetRequiredService_WithOnlyASecretRule_AppliesTheBuiltInPatternsOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddSecretLineRule(new SecretLineRule("^site-token (?<secret>\\S+)$")));
		ServiceProvider provider = Build(services);

		// Act
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		Assert.Equal(HostNormalizer.Instance.Normalize(UPTIME_CONFIGURATION, "lab_device"), normalizer.Normalize(UPTIME_CONFIGURATION, "lab_device"));
		Assert.False(normalizer.IsVolatileLine(STAMP_LINE_ONE, "vendor_x"));
	}

	/// <summary>
	/// Verifies that a registry without rules makes a normalizer with the built-in patterns only, over the families of the table it is given.
	/// </summary>
	[Fact]
	public void CreateNormalizer_WithoutVolatileRules_ReturnsANormalizerWithTheBuiltInPatternsOnly()
	{
		// Arrange
		ConfigRuleRegistry registry = ConfigRuleRegistry.For(new ServiceCollection());

		// Act
		ConfigNormalizer normalizer = registry.CreateNormalizer(ConfigFamilyTable.BuiltIn);

		// Assert
		Assert.Equal(HostNormalizer.Instance.Normalize(UPTIME_CONFIGURATION, "lab_device"), normalizer.Normalize(UPTIME_CONFIGURATION, "lab_device"));
		Assert.False(normalizer.IsVolatileLine(STAMP_LINE_ONE, "vendor_x"));
	}

	#endregion

	#region Plugin volatile rules

	/// <summary>
	/// Verifies that a rule scoped to a device type drops its line for that device type, in any case, and for no other, a name that carries a protocol suffix included.
	/// </summary>
	[Fact]
	public void Normalize_WithAScopedPluginRule_DropsTheLineOnlyForItsDeviceType()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(STAMP_PATTERN, "vendor_x", "A counter the vendor prints on every read.")));
		ConfigNormalizer normalizer = Build(services).GetRequiredService<ConfigNormalizer>();
		string text = "hostname r1\n" + STAMP_LINE_ONE + "\nend";

		// Act
		string own = normalizer.Normalize(text, "vendor_x");
		string ownUpper = normalizer.Normalize(text, "VENDOR_X");
		string withSuffix = normalizer.Normalize(text, "vendor_x_telnet");
		string other = normalizer.Normalize(text, "vendor_y");
		string none = normalizer.Normalize(text, null);

		// Assert
		Assert.False(HostNormalizer.Instance.IsVolatileLine(STAMP_LINE_ONE, "vendor_x"));
		Assert.Equal("hostname r1\nend", own);
		Assert.Equal("hostname r1\nend", ownUpper);
		Assert.Equal(text, withSuffix);
		Assert.Equal(text, other);
		Assert.Equal(text, none);
	}

	/// <summary>
	/// Verifies that a rule without a device type applies to every device type and to none.
	/// </summary>
	[Fact]
	public void Normalize_WithAnUnscopedPluginRule_DropsTheLineForEveryDeviceType()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(STAMP_PATTERN)));
		ConfigNormalizer normalizer = Build(services).GetRequiredService<ConfigNormalizer>();
		string text = "hostname r1\n" + STAMP_LINE_ONE + "\nend";

		// Act / Assert
		Assert.Equal("hostname r1\nend", normalizer.Normalize(text, "vendor_x"));
		Assert.Equal("hostname r1\nend", normalizer.Normalize(text, "cisco_ios"));
		Assert.Equal("hostname r1\nend", normalizer.Normalize(text, null));
	}

	/// <summary>
	/// Verifies that the rules of a plugin keep the built-in patterns: a built-in line is still dropped, and a rule scoped to a platform with a family of its own adds to the family's patterns.
	/// </summary>
	[Fact]
	public void Normalize_WithPluginRules_StillAppliesTheBuiltInPatterns()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(STAMP_PATTERN, "cisco_ios")));
		ConfigNormalizer normalizer = Build(services).GetRequiredService<ConfigNormalizer>();
		string text = "Building configuration...\nhostname r1\n" + STAMP_LINE_ONE + "\nend";

		// Act
		string normalized = normalizer.Normalize(text, "cisco_ios");

		// Assert
		Assert.Equal("hostname r1\nend", normalized);
	}

	/// <summary>
	/// Verifies, for every text of the corpus, that a plugin rule scoped to one device type changes the hash of that device type only: under every other device type the hash is the one the default normalizer makes.
	/// </summary>
	/// <param name="name">The corpus sample; its name is the device type.</param>
	[Theory]
	[MemberData(nameof(CorpusNames))]
	public void Hash_WithAPluginRuleForAnotherDeviceType_IsTheDefaultHash(string name)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(STAMP_PATTERN, "vendor_x")));
		ConfigNormalizer normalizer = Build(services).GetRequiredService<ConfigNormalizer>();
		string stamped = WithStamp(ConfigRedactorCorpus.Get(name).Text, STAMP_LINE_ONE);

		// Act
		string through = ConfigHash.ComputeNormalized(stamped, name, normalizer);

		// Assert
		Assert.Equal(ConfigHash.ComputeNormalized(stamped, name, HostNormalizer.Instance), through);
		Assert.Equal(ConfigHash.ComputeNormalized(ConfigRedactorCorpus.Get(name).Text, name, HostNormalizer.Instance), ConfigHash.ComputeNormalized(ConfigRedactorCorpus.Get(name).Text, name, normalizer));
	}

	/// <summary>
	/// Verifies that a plugin rule makes the hash of its device type stable across reads that differ only in the line it drops, while the default hash would see a change.
	/// </summary>
	[Fact]
	public void Hash_WithAPluginRuleForTheDeviceType_IgnoresTheVolatileLine()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(STAMP_PATTERN, "vendor_x")));
		ConfigNormalizer normalizer = Build(services).GetRequiredService<ConfigNormalizer>();
		string first = WithStamp("hostname r1", STAMP_LINE_ONE);
		string second = WithStamp("hostname r1", STAMP_LINE_TWO);

		// Act
		string hashFirst = ConfigHash.ComputeNormalized(first, "vendor_x", normalizer);
		string hashSecond = ConfigHash.ComputeNormalized(second, "vendor_x", normalizer);

		// Assert
		Assert.Equal(hashFirst, hashSecond);
		Assert.NotEqual(ConfigHash.ComputeNormalized(first, "vendor_x", HostNormalizer.Instance), ConfigHash.ComputeNormalized(second, "vendor_x", HostNormalizer.Instance));
		Assert.NotEqual(ConfigHash.ComputeNormalized(first, "vendor_x", HostNormalizer.Instance), hashFirst);
	}

	/// <summary>
	/// Verifies that the rules are shared by every credential domain: a rule added through a keyed builder reaches the normalizer that the default domain's client uses, because the hash must be a function of the device
	/// type and the text, not of the domain that asked.
	/// </summary>
	[Fact]
	public void Normalize_WithARuleAddedThroughAKeyedBuilder_AppliesToTheOneSharedNormalizer()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(STAMP_PATTERN, "vendor_x")));
		ServiceProvider provider = Build(services);

		// Act
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		Assert.Equal("hostname r1", normalizer.Normalize("hostname r1\n" + STAMP_LINE_ONE, "vendor_x"));
		Assert.Same(normalizer, provider.GetRequiredService<ConfigNormalizer>());
	}

	/// <summary>
	/// Verifies that rules added after <c>AddNetTiller</c> and rules added before the second domain are all in the one normalizer, in the order they were added.
	/// </summary>
	[Fact]
	public void Normalize_WithRulesAddedAtDifferentTimes_AppliesAllOfThem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(@"^! first \d+$", "vendor_x")));
		_ = services.AddNetTiller(serviceKey: "lab");
		_ = builder.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(@"^! second \d+$", "vendor_x")).AddVolatileLineRule(new VolatileLineRule(@"^! third \d+$")));
		ConfigNormalizer normalizer = Build(services).GetRequiredService<ConfigNormalizer>();

		// Act
		string normalized = normalizer.Normalize("a\n! first 1\n! second 2\n! third 3\nb", "vendor_x");

		// Assert
		Assert.Equal("a\nb", normalized);
	}

	/// <summary>
	/// Verifies that the normalizer is built when it is first asked for, from the rules at that time: two containers built from the same collection after a rule was added both see it.
	/// </summary>
	[Fact]
	public void GetRequiredService_FromTwoContainers_EachBuildsItsOwnNormalizerOverTheSameRules()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(STAMP_PATTERN, "vendor_x")));

		// Act
		ConfigNormalizer first = Build(services).GetRequiredService<ConfigNormalizer>();
		ConfigNormalizer second = Build(services).GetRequiredService<ConfigNormalizer>();

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(first.Normalize("a\n" + STAMP_LINE_ONE, "vendor_x"), second.Normalize("a\n" + STAMP_LINE_ONE, "vendor_x"));
	}

	#endregion

	#region A normalizer of the host

	/// <summary>
	/// Verifies that a normalizer the host registered before <c>AddNetTiller</c> wins, like the other shared singletons, and that the volatile-line rules of a plugin then have no effect on it.
	/// </summary>
	[Fact]
	public void GetRequiredService_WithAHostNormalizer_IsTheHostsInstance()
	{
		// Arrange
		ConfigNormalizerOptions hostOptions = new();
		hostOptions.AdditionalPatterns.Add(@"^! host-only \d+$");
		ConfigNormalizer hostNormalizer = new(hostOptions);
		ServiceCollection services = new();
		_ = services.AddSingleton(hostNormalizer);
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(STAMP_PATTERN, "vendor_x")));
		ServiceProvider provider = Build(services);

		// Act
		ConfigNormalizer normalizer = provider.GetRequiredService<ConfigNormalizer>();

		// Assert
		Assert.Same(hostNormalizer, normalizer);
		Assert.Equal("a\n" + STAMP_LINE_ONE, normalizer.Normalize("a\n" + STAMP_LINE_ONE, "vendor_x"));
	}

	#endregion
}
