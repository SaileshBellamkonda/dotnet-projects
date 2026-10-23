// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of a verb that supplies a driver whose class is internal, written the way a vendor package writes one: the class is not visible to the host, and the verb is.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InternalDriverVerbTests
{
	/// <summary>
	/// Verifies that a verb works while its driver class is internal: the definition hands the registry a factory that returns the public base class, the registry creates the internal class for a session, and the factory is given
	/// the description of the definition.
	/// </summary>
	[Fact]
	public void AddVerb_WhileTheDriverClassIsInternal_RegistersAndCreatesTheDriver()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.AddInternalAcmeDriver());

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		DeviceDriver driver = registry.Resolve("internal_acme");

		// Assert
		Assert.False(typeof(InternalAcmeDriver).IsVisible);
		Assert.IsType<InternalAcmeDriver>(driver);
		Assert.Same(InternalAcmeVerbs.Platform, driver.Platform);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, "internal_acme", FeatureAction.Added, FeatureScope.Container, null, InternalAcmeVerbs.OWNER), Assert.Single(DriverScopes.CatalogOf(services).Effective));
	}

	/// <summary>
	/// Verifies that the removal verb of the same package removes the driver and what hangs on it, and that adding the verb again after a removal registers the driver again.
	/// </summary>
	[Fact]
	public void RemoveVerb_WhileTheDriverClassIsInternal_RemovesTheDriver()
	{
		// Arrange
		ServiceCollection removed = DriverScopes.Configure(static drivers => drivers.AddInternalAcmeDriver().RemoveInternalAcmeDriver());
		ServiceCollection again = DriverScopes.Configure(static drivers => drivers.AddInternalAcmeDriver().RemoveInternalAcmeDriver().AddInternalAcmeDriver());

		// Act
		DeviceDriverRegistry without = DriverScopes.RegistryOf(removed);
		DeviceDriverRegistry with = DriverScopes.RegistryOf(again);

		// Assert
		Assert.False(without.IsSupported("internal_acme"));
		Assert.IsType<InternalAcmeDriver>(with.Resolve("internal_acme"));
		Assert.Empty(DriverScopes.CatalogOf(again).Findings);
	}
}

/// <summary>
/// A driver that a package keeps internal: nothing outside the assembly can name it.
/// </summary>
/// <param name="descriptor">The description of the platform.</param>
internal sealed class InternalAcmeDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor);

/// <summary>
/// The verbs of the package that supplies <see cref="InternalAcmeDriver"/>: public, on the drivers scope, built from the primitives.
/// </summary>
internal static class InternalAcmeVerbs
{
	/// <summary>The owner: the name of this assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Core.Tests";

	internal static PlatformDescriptor Platform { get; } = new() { Name = "internal_acme" };

	/// <summary>Adds the driver.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same scope.</returns>
	public static IDriversBuilder AddInternalAcmeDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.Add(OWNER, new DriverDefinition("Acme", Platform, static platform => new InternalAcmeDriver(platform)));
	}

	/// <summary>Removes the driver.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same scope.</returns>
	public static IDriversBuilder RemoveInternalAcmeDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.Remove(OWNER, "internal_acme");
	}
}
