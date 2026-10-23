// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests that the file inventory source is not a default group: it is absent after <c>AddNetTiller</c> and after <c>RemoveDefaults</c>, and it is in the registry and in the catalog only once <c>AddInventorySource</c> adds it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileInventoryOptInTests : IDisposable
{
	private readonly TempDirectory _temp = new();

	/// <inheritdoc/>
	public void Dispose() => _temp.Dispose();

	/// <summary>
	/// Verifies that no inventory source is registered, listed in the catalog or found in the registry after the defaults, with or without <c>RemoveDefaults</c>.
	/// </summary>
	/// <param name="removeDefaults">Whether <c>RemoveDefaults</c> is called.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddNetTiller_WithoutAnInventoryVerb_HasNoInventorySource(bool removeDefaults)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (removeDefaults)
		{
			_ = builder.RemoveDefaults();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InventorySourceRegistry registry = provider.GetRequiredService<InventorySourceRegistry>();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Empty(registry.All);
		Assert.Null(registry.Find(DeviceInventoryFileOptions.DEFAULT_NAME));
		Assert.Empty(provider.GetServices<IDeviceInventorySource>());
		Assert.DoesNotContain(catalog.History, static record => record.Seam == FeatureSeams.INVENTORY_SOURCE);
	}

	/// <summary>
	/// Verifies that <c>AddInventorySource</c> adds the file source to the registry and the catalog, and that <c>RemoveDefaults</c> after it leaves it.
	/// </summary>
	[Fact]
	public void AddInventorySource_WithTheFileSource_AddsItToTheRegistryAndTheCatalog()
	{
		// Arrange
		FileDeviceInventorySource source = new(new DeviceInventoryFileOptions { Root = _temp.Path, Path = "inventory.json" });
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureState(state => state.AddInventorySource(source)).RemoveDefaults();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InventorySourceRegistry registry = provider.GetRequiredService<InventorySourceRegistry>();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Same(source, registry.Find(DeviceInventoryFileOptions.DEFAULT_NAME));
		_ = Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.INVENTORY_SOURCE);
	}
}
