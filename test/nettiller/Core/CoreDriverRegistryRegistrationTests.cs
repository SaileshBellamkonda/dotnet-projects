// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Features;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how <c>AddNetTiller</c> provides the driver registry: the registration seeds the driver model with the built-in drivers, the registry of the container is built from that model, a registry that the application
/// registered first is kept, and a container whose model is gone is refused with a fixed text instead of falling back to the static default.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoreDriverRegistryRegistrationTests
{
	private const string NO_DRIVER_MODEL = "The driver registry is built from the drivers of the NetTiller registration, and this container holds none. Register NetTiller with AddNetTiller, which seeds the drivers that ConfigureDrivers changes.";

	/// <summary>
	/// Verifies that <c>AddNetTiller</c> alone puts the driver model into the collection, with the built-in drivers, before any driver verb is called.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_SeedsTheDriverModelWithTheBuiltInDrivers()
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = services.AddNetTiller();

		// Assert
		DriverModel model = Assert.IsType<DriverModel>(DriverModel.Find(services));
		Assert.Equal(DeviceDriverRegistry.Default.DeviceTypes.Count, model.Build().DeviceTypes.Count);
		Assert.Contains(model.Drivers, static entry => entry.Name == "generic");
		Assert.DoesNotContain(model.Drivers, static entry => entry.Name is "linux" or "vyos" or "cisco_nxos");
	}

	/// <summary>
	/// Verifies that the registry of a container with no driver verb is built from the seeded model, once, and is not the static default, which the container does not hand out.
	/// </summary>
	[Fact]
	public void DriverRegistry_OfAContainerWithoutAnyDriverVerb_IsBuiltFromTheModelAndIsShared()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "lab");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotSame(DeviceDriverRegistry.Default, registry);
		Assert.Same(registry, provider.GetRequiredService<DeviceDriverRegistry>());
		Assert.True(registry.IsSupported("generic"));
		Assert.False(registry.IsSupported("cisco_nxos"));
		Assert.False(registry.IsSupported("linux"));
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], key => Assert.False(registry.IsSupported(key), key));
	}

	/// <summary>
	/// Verifies that a registry that the application registered before <c>AddNetTiller</c> is the one the container hands out.
	/// </summary>
	[Fact]
	public void DriverRegistry_WhenTheApplicationRegisteredItsOwnFirst_IsTheApplicationsRegistry()
	{
		// Arrange
		DeviceDriverRegistry own = TestRegistries.Build(static drivers => drivers.RemoveDriver("cisco_nxos"));
		ServiceCollection services = [];
		_ = services.AddSingleton(own);
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Same(own, registry);
		Assert.False(registry.IsSupported("cisco_nxos"));
	}

	/// <summary>
	/// Verifies that a container that holds no driver model is refused with the fixed text: the registry has no fallback to the static default.
	/// </summary>
	[Fact]
	public void DriverRegistry_WhenTheContainerHoldsNoDriverModel_IsRefusedWithTheFixedText()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		_ = services.RemoveAll<DriverModel>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<DeviceDriverRegistry>());

		// Assert
		Assert.Equal(NO_DRIVER_MODEL, failure.Message);
	}
}
