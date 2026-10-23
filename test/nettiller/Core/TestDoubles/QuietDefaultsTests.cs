// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="QuietDefaults"/>: the helper that adds NetTiller without writing to the feature log must register what a plain <c>AddNetTiller</c> registers, so that the many tests that start from it run on the services of
/// production and cannot drift from the default groups unseen.
/// </summary>
/// <remarks>
/// <para>
/// A plain <c>AddNetTiller</c> registers, on top of the services that the quiet one registers, the machinery of the feature log: the log, the validators that fail the options while the log holds a problem, the start check of a host
/// and the registry of the configuration rules, all of which the default groups need because they record themselves. That difference is pinned here once, so a registration that a default group adds without being listed in
/// it, or that the helper stops repeating, fails a test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class QuietDefaultsTests
{
	private const string SERVICE_KEY = "lab";

	/// <summary>The registrations that a plain <c>AddNetTiller</c> makes and the quiet one does not: the machinery of the feature log, sorted as <see cref="RegistrationSet.Of"/> sorts them.</summary>
	private static readonly string[] _featureLogMachinery =
	[
		"Singleton GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry => instance GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry",
		"Singleton GoldBull.NetTiller.Core.Features.FeatureLog => instance GoldBull.NetTiller.Core.Features.FeatureLog",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureStartupOptions] => factory",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureValidationOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IStartupValidator => type Microsoft.Extensions.Options.StartupValidator",
	];

	private static string[] WithMachinery(IServiceCollection quiet) => [.. RegistrationSet.Of(quiet).Concat(_featureLogMachinery).Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies that a plain <c>AddNetTiller</c> on an empty collection registers exactly what the quiet one registers and the machinery of the feature log, in both directions: nothing is missing from the helper and nothing is extra.
	/// </summary>
	[Fact]
	public void AddNetTillerWithoutDefaultRecords_ToAnEmptyCollection_RegistersWhatAPlainAddNetTillerRegistersExceptTheFeatureLogMachinery()
	{
		// Arrange
		ServiceCollection quiet = new();
		ServiceCollection plain = new();

		// Act
		_ = quiet.AddNetTillerWithoutDefaultRecords();
		_ = plain.AddNetTiller();

		// Assert
		Assert.Equal(RegistrationSet.Of(plain), WithMachinery(quiet));
		Assert.DoesNotContain(quiet, static descriptor => descriptor.ServiceType == typeof(FeatureLog));
	}

	/// <summary>
	/// Verifies the same equality for a keyed credential domain, which the groups of the container must not register a second time.
	/// </summary>
	[Fact]
	public void AddNetTillerWithoutDefaultRecords_WithAServiceKey_RegistersWhatAPlainAddNetTillerRegistersExceptTheFeatureLogMachinery()
	{
		// Arrange
		ServiceCollection quiet = new();
		ServiceCollection plain = new();

		// Act
		_ = quiet.AddNetTillerWithoutDefaultRecords(serviceKey: SERVICE_KEY);
		_ = plain.AddNetTiller(serviceKey: SERVICE_KEY);

		// Assert
		Assert.Equal(RegistrationSet.Of(plain), WithMachinery(quiet));
	}

	/// <summary>
	/// Verifies that the configuration-section overload registers what the plain overload registers, the section binding included.
	/// </summary>
	[Fact]
	public void AddNetTillerWithoutDefaultRecords_WithAConfigurationSection_RegistersWhatAPlainAddNetTillerRegistersExceptTheFeatureLogMachinery()
	{
		// Arrange
		ServiceCollection quiet = new();
		ServiceCollection plain = new();

		// Act
		_ = quiet.AddNetTillerWithoutDefaultRecords("NetTiller");
		_ = plain.AddNetTiller("NetTiller");

		// Assert
		Assert.Equal(RegistrationSet.Of(plain), WithMachinery(quiet));
	}

	/// <summary>
	/// Verifies that the services which the helper repeats resolve to the same implementations as the services of the groups, because a factory is described as a factory and the equality above cannot tell two factories apart.
	/// </summary>
	[Fact]
	public void AddNetTillerWithoutDefaultRecords_ResolvesTheDetectorAndTheLeaseCoordinatorOfTheDefaultGroups()
	{
		// Arrange
		ServiceCollection quiet = new();
		ServiceCollection plain = new();
		_ = quiet.AddNetTillerWithoutDefaultRecords();
		_ = plain.AddNetTiller();
		using ServiceProvider quietProvider = quiet.BuildServiceProvider();
		using ServiceProvider plainProvider = plain.BuildServiceProvider();

		// Act
		Type quietDetector = quietProvider.GetRequiredService<IDeviceTypeDetector>().GetType();
		Type plainDetector = plainProvider.GetRequiredService<IDeviceTypeDetector>().GetType();
		Type quietLeases = quietProvider.GetRequiredService<IDeviceLeaseCoordinator>().GetType();
		Type plainLeases = plainProvider.GetRequiredService<IDeviceLeaseCoordinator>().GetType();

		// Assert
		Assert.Equal(plainDetector, quietDetector);
		Assert.Equal(plainLeases, quietLeases);
	}

	/// <summary>
	/// Verifies that the helper writes nothing to the feature log, which is the reason it exists: a collection made here has no log until a test writes to it.
	/// </summary>
	[Fact]
	public void AddNetTillerWithoutDefaultRecords_ToAnEmptyCollection_WritesNothingToTheCatalog()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Empty(catalog.History);
		Assert.Empty(catalog.Findings);
	}
}
