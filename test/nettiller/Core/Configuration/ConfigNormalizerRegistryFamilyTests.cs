// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests that the <see cref="ConfigNormalizer"/> that the container hands to the client takes the config family of a device type from the driver registry of the container: a platform of the registry is normalized
/// by the family its description names, a platform that the registry lacks has no family, and a normalizer without the registry of the container knows no platform of the host.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigNormalizerRegistryFamilyTests : IDisposable
{
	// A line that only the rule of one family drops and a line that only the rule of another family drops (both rules are added by every container of this class, for two families of the tests' own making): a normalizer that applies one family keeps
	// the other line, one that applies every family drops both.
	private const string ACME_LINE = "acme-checksum:0123456789abcdef0123456789abcdef";

	private const string OTHER_LINE = "other-progress...";

	private const string INPUT = "hostname r1\n" + ACME_LINE + "\n" + OTHER_LINE + "\nend";

	private const string ACME_FAMILY_OUTPUT = "hostname r1\n" + OTHER_LINE + "\nend";

	private static readonly ConfigFamilyId _acmeFamily = ConfigFamilyId.FromName("acme_family");

	private static readonly ConfigFamilyId _otherFamily = ConfigFamilyId.FromName("other_family");

	private static readonly FamilyVolatileLineRule _acmeRule = new(_acmeFamily, @"^acme-checksum:[0-9a-f]+$", "A checksum that changes on every read.");

	private static readonly FamilyVolatileLineRule _otherRule = new(_otherFamily, @"^other-progress\.\.\.$", "A progress message that belongs to the command.");

	private const string EVERY_FAMILY_OUTPUT = "hostname r1\nend";

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static PlatformDescriptor Acme() =>
		VendorDescriptors.Frr() with { Name = "acme_os", Aliases = [], TemplatePlatform = "acme_os", ConfigFamily = _acmeFamily };

	private ConfigNormalizer NormalizerOf(Action<IDriversBuilder> configure, Func<INetTillerBuilder, INetTillerBuilder>? extend = null)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(configure);
		_ = builder.ConfigureConfigRules(static rules => rules.AddFamilyVolatileLineRule(_acmeRule).AddFamilyVolatileLineRule(_otherRule));
		_ = extend?.Invoke(builder);
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	/// <summary>
	/// Verifies that a platform a host registered is normalized by the family of its description, under its name, in any case, and an alias of the registry.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("acme_os")]
	[InlineData("ACME_OS")]
	[InlineData("acme_alias")]
	public void Normalize_ForAPlatformOfTheRegistry_AppliesTheFamilyOfItsDescription(string deviceType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddDriver("acme_os", static () => new DescriptorDriver(Acme())).AddAlias("acme_alias", "acme_os"));

		// Act
		string normalized = normalizer.Normalize(INPUT, deviceType);

		// Assert
		Assert.Equal(ACME_FAMILY_OUTPUT, normalized);
	}

	/// <summary>
	/// Verifies that a normalizer without the registry of the container, one made over the built-in table with the same family rules, does not know the platform of a host: it applies every family to it, as to any unknown device type, while the normalizer of the
	/// container applies the family of the description of the platform.
	/// </summary>
	[Fact]
	public void Normalize_ThroughANormalizerWithoutTheRegistryOfTheHost_ForAPlatformOfAHost_AppliesEveryFamily()
	{
		// Arrange
		ConfigNormalizer ofTheHost = NormalizerOf(static drivers => drivers.AddDriver("acme_os", static () => new DescriptorDriver(Acme())));
		ConfigNormalizer withoutTheRegistry = new(options: null, ConfigFamilyTable.BuiltIn, familyRules: [_acmeRule, _otherRule]);

		// Act
		string withTheRegistry = ofTheHost.Normalize(INPUT, "acme_os");
		string withoutIt = withoutTheRegistry.Normalize(INPUT, "acme_os");

		// Assert
		Assert.Equal(ACME_FAMILY_OUTPUT, withTheRegistry);
		Assert.Equal(EVERY_FAMILY_OUTPUT, withoutIt);
	}

	/// <summary>
	/// Verifies that a platform keeps its family while the registry holds it, and has none when the registry lacks it: the container reads the registry, not a list of platforms. The platform is a probe platform whose family is a family of its own.
	/// </summary>
	[Fact]
	public void Normalize_ForAPlatformTheRegistryLacks_AppliesEveryFamily()
	{
		// Arrange
		ConfigNormalizer withPlatform = NormalizerOf(static drivers => drivers.AddProbeDevices());
		ConfigNormalizer withoutPlatform = NormalizerOf(static _ => { });

		// Act
		string withDriver = withPlatform.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);
		string withoutDriver = withoutPlatform.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal(INPUT, withDriver);
		Assert.Equal(EVERY_FAMILY_OUTPUT, withoutDriver);
	}

	/// <summary>
	/// Verifies that a volatile-line rule of the host and the family of a platform of the registry both apply: the rule drops its own line, and the family still decides which built-in lines go.
	/// </summary>
	[Fact]
	public void Normalize_ForAPlatformOfTheRegistry_WithAHostRule_AppliesTheRuleAndTheFamily()
	{
		// Arrange
		const string STAMP = "! rotating-stamp 1001";
		ConfigNormalizer normalizer = NormalizerOf(
			static drivers => drivers.AddDriver("acme_os", static () => new DescriptorDriver(Acme())),
			static builder => builder.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(@"^! rotating-stamp \d+$", "acme_os", "A counter the vendor prints on every read."))));

		// Act
		string normalized = normalizer.Normalize(INPUT + "\n" + STAMP, "acme_os");

		// Assert
		Assert.Equal(ACME_FAMILY_OUTPUT, normalized);
	}
}
