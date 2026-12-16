// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class DriversBuilderTests
{
	#region The opener and the credential domains

	/// <summary>
	/// Verifies that the callback runs before the opener returns, with the scope of the builder it was called on, and that the opener returns that builder.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_RunsTheCallbackAtOnceWithTheScopeOfTheBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder keyed = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");
		IDriversBuilder? seen = null;
		bool ran = false;

		// Act
		INetTillerBuilder returned = keyed.ConfigureDrivers(drivers =>
		{
			ran = true;
			seen = drivers;
		});

		// Assert
		Assert.True(ran);
		Assert.Same(keyed, returned);
		Assert.Same(services, seen!.Services);
		Assert.Equal("lab", seen.Name);
	}

	/// <summary>
	/// Verifies that an exception of the callback reaches the caller unchanged, at the call and not when the registry is first resolved, and that what the callback did before it threw stays done.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_WhenTheCallbackThrows_ThrowsAtTheCallAndKeepsWhatWasDone()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		InvalidOperationException boom = new("boom");

		// Act
		InvalidOperationException caught = Assert.Throws<InvalidOperationException>(() => builder.ConfigureDrivers(drivers =>
		{
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os"));
			throw boom;
		}));

		// Assert
		Assert.Same(boom, caught);
		Assert.True(DriverScopes.RegistryOf(services).IsSupported("acme_os"));
	}

	/// <summary>
	/// Verifies that the verbs apply in the order they are called, across callbacks and across builders: a driver that is removed and added again is there, and one that is added and removed is not.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_AppliesTheVerbsInCallOrderAcrossBuilders()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder first = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");
		_ = first.ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("kept_os")).Add(OWNER, DriverScopes.Definition("gone_os")));
		_ = lab.ConfigureDrivers(static drivers => drivers.Remove(OWNER, "gone_os").Remove(OWNER, "kept_os"));
		_ = first.ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("kept_os")));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.True(registry.IsSupported("kept_os"));
		Assert.False(registry.IsSupported("gone_os"));
		Assert.Equal(
			[
				(FeatureAction.Added, "kept_os", null),
				(FeatureAction.Added, "gone_os", null),
				(FeatureAction.Removed, "gone_os", "lab"),
				(FeatureAction.Removed, "kept_os", "lab"),
				(FeatureAction.Added, "kept_os", null),
			],
			catalog.History.Where(static record => record.Seam == FeatureSeams.DRIVER).Select(static record => (record.Action, record.Key, record.Domain)));
	}

	/// <summary>
	/// Verifies that a driver verb called from the builder of a credential domain is information that it applies to every domain, and that the driver is there for every domain.
	/// </summary>
	[Fact]
	public void Add_FromAKeyedBuilder_IsInformationThatItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")));

		// Act
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "acme_os", "lab", FeatureSeverity.Information, EVERY_DOMAIN, OWNER), Assert.Single(catalog.Findings));
		Assert.True(catalog.Has(FeatureSeams.DRIVER, "acme_os", null));
		Assert.True(catalog.Has(FeatureSeams.DRIVER, "acme_os", "other"));
	}

	/// <summary>
	/// Verifies that the registry is built when it is first resolved: a verb that is called after that is recorded but not seen by the registry.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_AfterTheRegistryWasResolved_IsNotSeenByIt()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("early_os")));
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		_ = new DriversBuilder(services, null).Add(OWNER, DriverScopes.Definition("late_os"));

		// Assert
		Assert.Same(registry, provider.GetRequiredService<DeviceDriverRegistry>());
		Assert.True(registry.IsSupported("early_os"));
		Assert.False(registry.IsSupported("late_os"));
	}

	/// <summary>
	/// Verifies that the opener refuses a missing builder and a missing callback.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_WithoutABuilderOrACallback_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.ConfigureDrivers(null!, static _ => { })).ParamName);
		Assert.Equal("configure", Assert.Throws<ArgumentNullException>(() => builder.ConfigureDrivers(null!)).ParamName);
	}

	/// <summary>
	/// Verifies that a driver verb is a recorded operation, so a registry that the application registered, which is used as it is, makes the options fail with the number of operations that it leaves unused.
	/// </summary>
	[Fact]
	public void Add_WithARegistryTheApplicationRegistered_FailsTheOptionsWithTheNumberOfUnusedOperations()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")).RemoveDriver("acme_os"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(["2 driver operation(s) were recorded, but the DeviceDriverRegistry in this container was registered by the application and is used as it is, so none of them applies. Remove that registration, or build that registry with the same drivers."], failure.Failures);
		Assert.Same(AllDrivers.Registry, provider.GetRequiredService<DeviceDriverRegistry>());
	}

	#endregion
}
