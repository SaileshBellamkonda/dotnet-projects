// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class DriversBuilderTests
{
	#region Remove

	/// <summary>
	/// Verifies that removing a driver removes every key of its platform, its aliases included, and leaves the other drivers, and that it records the removal with the actor as the owner.
	/// </summary>
	[Fact]
	public void Remove_ADriver_RemovesEveryKeyOfItsPlatform()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old", "acme_older"))
			.Add(OWNER, DriverScopes.Definition("beta_os"))
			.Remove(OWNER, "acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		foreach (string key in (string[])["acme_os", "acme_old", "acme_older"])
		{
			Assert.False(registry.IsSupported(key), key);
		}

		Assert.DoesNotContain(registry.DeviceTypes, key => registry.TryGetPlatform(key, out PlatformDescriptor? platform) && platform.Name == "acme_os");
		Assert.True(registry.IsSupported("beta_os"));
		Assert.True(registry.IsSupported("generic"));
		Assert.Contains(new FeatureRecord(FeatureSeams.DRIVER, "acme_os", FeatureAction.Removed, FeatureScope.Container, null, OWNER), catalog.History);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that removing a key that is not the key of a driver removes nothing and is information, and that an alias of a driver is not its key.
	/// </summary>
	[Fact]
	public void Remove_AKeyThatIsNotADriver_IsInformationAndRemovesNothing()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old")).Remove(OWNER, "nowhere_os").Remove(OWNER, "acme_old"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.DRIVER, "nowhere_os", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, OWNER),
				new FeatureFinding(FeatureSeams.DRIVER, "acme_old", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, OWNER),
			],
			DriverScopes.Findings(services, FeatureSeams.DRIVER));
		Assert.True(registry.IsSupported("acme_old"));
		Assert.True(registry.IsSupported("acme_os"));
	}

	/// <summary>
	/// Verifies that the generic driver, which serves the terminal servers too, is protected: removing it by its key or by the name of the terminal server is a problem and changes nothing.
	/// </summary>
	/// <param name="deviceType">The name the removal is asked for.</param>
	[Theory]
	[InlineData("generic")]
	[InlineData("terminal_server")]
	[InlineData("generic_termserver")]
	public void Remove_TheGenericDriver_IsAProblemAndChangesNothing(string deviceType)
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.RemoveDriver(deviceType));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, deviceType, null, FeatureSeverity.Problem, PROTECTED, "GoldBull.NetTiller.Core"), Assert.Single(DriverScopes.Findings(services, FeatureSeams.DRIVER)));
		Assert.True(registry.IsSupported("generic"));
		Assert.True(registry.IsSupported("terminal_server"));
		Assert.True(registry.IsSupported("generic_termserver"));
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor that is recorded and never a filter: a package removes the driver another package added.
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwnerThanTheOneThatAdded_RemovesTheDriverAndRecordsTheActor()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")).Remove(OTHER, "acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.False(registry.IsSupported("acme_os"));
		Assert.Empty(catalog.Effective);
		Assert.Equal(
			[FeatureAction.Added, FeatureAction.Removed],
			catalog.History.Select(static record => record.Action));
		Assert.Equal(OTHER, catalog.History[1].Owner);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a key that has been removed can be added again, as a new driver, by the same owner or by another.
	/// </summary>
	[Fact]
	public void Remove_ThenAddTheKeyAgain_RegistersTheNewDriver()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os", "First"))
			.Remove(OWNER, "acme_os")
			.Add(OTHER, DriverScopes.Definition("acme_os", "Second")));

		// Act
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Equal(OTHER, Assert.Single(catalog.Effective).Owner);
		Assert.Empty(catalog.Findings);
		Assert.True(DriverScopes.RegistryOf(services).IsSupported("acme_os"));
	}

	#endregion

	#region Remove a group

	/// <summary>
	/// Verifies that removing a group removes every driver of the group, whatever the case of the name, and nothing else.
	/// </summary>
	[Fact]
	public void RemoveGroup_OfAGroupOfDrivers_RemovesEveryDriverOfTheGroup()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old", "acme_older"))
			.Add(OWNER, DriverScopes.Definition("beta_os", "Other"))
			.RemoveGroup("ACME"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		foreach (string key in (string[])["acme_os", "acme_old", "acme_older"])
		{
			Assert.False(registry.IsSupported(key), key);
		}

		foreach (string key in (string[])["beta_os", "generic"])
		{
			Assert.True(registry.IsSupported(key), key);
		}
	}

	/// <summary>
	/// Verifies that a group that has no driver removes nothing and is information, and that the generic driver is not reached by the group it is in.
	/// </summary>
	[Fact]
	public void RemoveGroup_OfAnAbsentGroupOrTheGenericGroup_IsInformationAndRemovesNothing()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.RemoveGroup("Nowhere").RemoveGroup("Generic"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.DRIVER, "Nowhere", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, "GoldBull.NetTiller.Core"),
				new FeatureFinding(FeatureSeams.DRIVER, "Generic", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, "GoldBull.NetTiller.Core"),
			],
			DriverScopes.Findings(services, FeatureSeams.DRIVER));
		Assert.True(registry.IsSupported("generic"));
		Assert.True(registry.IsSupported("terminal_server"));
	}

	/// <summary>
	/// Verifies that a group goes in the reverse order of its additions, so a driver that falls back to an earlier one of the group is gone before the fallback is cut, and no fallback is reported for a driver that goes
	/// anyway.
	/// </summary>
	[Fact]
	public void RemoveGroup_OfAGroupWhoseSecondDriverFallsBackToTheFirst_ReportsNoFallbackForADriverThatGoesAnyway()
	{
		// Arrange
		DriverDefinition first = new("Acme", new PlatformDescriptor { Name = "acme_base", Aliases = ["acme_old"], TemplatePlatform = "acme_old" }, static platform => new DescriptorDriver(platform));
		DriverDefinition second = new("Acme", new PlatformDescriptor { Name = "acme_next", TemplatePlatform = "acme_next", TemplateFallbackPlatforms = ["acme_old"] }, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.Add(OWNER, first).Add(OWNER, second).RemoveGroup("Acme"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.False(registry.IsSupported("acme_base"));
		Assert.False(registry.IsSupported("acme_old"));
		Assert.False(registry.IsSupported("acme_next"));
		Assert.Empty(DriverScopes.Findings(services, FeatureSeams.DRIVER));
	}

	#endregion
}
