// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Tests that a host resolves the state source registry and the inventory source registry from the container after <c>AddNetTiller</c> alone: both exist, empty, without any
/// source, preference or plugin having been registered.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateRegistriesResolvableTests
{
	/// <summary>
	/// Verifies that the state source registry is resolvable and lists nothing when nothing was registered.
	/// </summary>
	[Fact]
	public void StateSourceRegistry_AfterAddNetTillerAlone_IsResolvableAndEmpty()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StateSourceRegistry registry = provider.GetRequiredService<StateSourceRegistry>();

		// Assert
		Assert.Empty(registry.All);
		Assert.Empty(registry.For("cisco_ios"));
		Assert.Same(registry, provider.GetRequiredService<StateSourceRegistry>());
	}

	/// <summary>
	/// Verifies that the inventory source registry is resolvable and lists nothing when nothing was registered.
	/// </summary>
	[Fact]
	public void InventorySourceRegistry_AfterAddNetTillerAlone_IsResolvableAndEmpty()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InventorySourceRegistry registry = provider.GetRequiredService<InventorySourceRegistry>();

		// Assert
		Assert.Empty(registry.All);
		Assert.Null(registry.Find("anything"));
		Assert.Same(registry, provider.GetRequiredService<InventorySourceRegistry>());
	}
}
