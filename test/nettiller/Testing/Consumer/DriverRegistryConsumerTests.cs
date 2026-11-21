// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Consumer;

/// <summary>
/// Consumer-style tests of the driver registry of a host that is built in the container: what a project that references the test-support package reads from the registry to check that its test host holds the drivers it expects, with no helper of a test library.
/// </summary>
/// <remarks>
/// The tests use only the public surface of the packages: the registration of NetTiller, the verb of the umbrella package that adds the default drivers, the verb of the drivers scope that adds a driver of the consumer's own, and the registry that the container resolves.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverRegistryConsumerTests : IAsyncDisposable
{
	private ServiceProvider? _provider;

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_provider is not null)
		{
			await _provider.DisposeAsync();
		}
	}

	/// <summary>
	/// Verifies that the registry of a host built with the verb of the umbrella package resolves a driver and describes a platform for each device type that the umbrella adds, and for the experimental platforms that the lab host adds by name (a row for each device type of each vendor package it references today, so a vendor that leaves the verb leaves a failing
	/// row), for the generic driver, and for the driver that the consumer added to the same drivers scope, and that the platform that the registry describes for a device type carries that device type as its name.
	/// </summary>
	/// <param name="deviceType">The device type that the registry is asked for.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("mikrotik_routeros")]
	[InlineData("nokia_srl")]
	[InlineData("paloalto_panos")]
	[InlineData("fortinet")]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	[InlineData("linux")]
	[InlineData("frr")]
	[InlineData("vyos")]
	[InlineData("arista_eos")]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	[InlineData("generic")]
	[InlineData("lab_candidate")]
	public void Registry_OfAHostWithTheDefaultDriversVerb_ResolvesTheDriverOfTheDeviceType(string deviceType)
	{
		// Arrange
		(ServiceCollection services, _) = LabHost.Register(new ManualTimeProvider());
		_provider = LabHost.BuildProvider(services);

		// Act
		DeviceDriverRegistry registry = _provider.GetRequiredService<DeviceDriverRegistry>();
		bool resolved = registry.TryResolve(deviceType, out DeviceDriver? driver);
		bool described = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);

		// Assert
		Assert.True(resolved);
		Assert.NotNull(driver);
		Assert.True(described);
		Assert.Equal(deviceType, platform!.Name);
	}

	/// <summary>
	/// Verifies that the registry of a host built with the verb of the umbrella package resolves the driver of each alias of a platform that the umbrella adds and describes the platform of the alias by the name of the platform and not by the alias: the two aliases
	/// of VyOS reach the same driver as its name and the platform that is named <c>vyos</c>.
	/// </summary>
	/// <param name="alias">The alias that the registry is asked for.</param>
	/// <param name="name">The name of the platform that the registry describes for the alias.</param>
	[Theory]
	[InlineData("vyatta_vyos", "vyos")]
	[InlineData("brocade_vyos", "vyos")]
	public void Registry_OfAHostWithTheDefaultDriversVerb_ResolvesTheAliasOfAPlatformToTheDriverOfItsName(string alias, string name)
	{
		// Arrange
		(ServiceCollection services, _) = LabHost.Register(new ManualTimeProvider());
		_provider = LabHost.BuildProvider(services);

		// Act
		DeviceDriverRegistry registry = _provider.GetRequiredService<DeviceDriverRegistry>();
		bool resolved = registry.TryResolve(alias, out DeviceDriver? driver);
		bool described = registry.TryGetPlatform(alias, out PlatformDescriptor? platform);
		bool named = registry.TryResolve(name, out DeviceDriver? byName);

		// Assert
		Assert.True(resolved);
		Assert.True(described);
		Assert.True(named);
		Assert.Equal(name, platform!.Name);
		Assert.Equal(byName!.GetType(), driver!.GetType());
	}

	/// <summary>
	/// Verifies that the registry of a host built with the verb of the umbrella package resolves the two aliases of the Cisco IOS driver (IOS XE and the IOS wireless controller) to the driver of IOS, and describes for each of them the platform of IOS: the name that the
	/// registry gives is the one of the platform, not the alias that was asked for.
	/// </summary>
	/// <param name="alias">The alias that the registry is asked for.</param>
	[Theory]
	[InlineData("cisco_xe")]
	[InlineData("cisco_ioswlc")]
	public void Registry_OfAHostWithTheDefaultDriversVerb_ResolvesTheAliasesOfTheIosDriverToThePlatformOfIos(string alias)
	{
		// Arrange
		(ServiceCollection services, _) = LabHost.Register(new ManualTimeProvider());
		_provider = LabHost.BuildProvider(services);

		// Act
		DeviceDriverRegistry registry = _provider.GetRequiredService<DeviceDriverRegistry>();
		bool resolved = registry.TryResolve(alias, out DeviceDriver? driver);
		bool described = registry.TryGetPlatform(alias, out PlatformDescriptor? platform);

		// Assert
		Assert.True(resolved);
		Assert.NotNull(driver);
		Assert.Equal("CiscoIosDriver", driver.GetType().Name);
		Assert.True(described);
		Assert.Equal("cisco_ios", platform!.Name);
	}

	/// <summary>
	/// Verifies that a host that did not add the Cisco drivers resolves no Cisco device type: the registry of the container of NetTiller with no vendor driver says that neither the platform names nor the aliases of the Cisco drivers are supported, so a consumer that expects
	/// them has to add them (with the verb of the Cisco package or the one of the umbrella package).
	/// </summary>
	/// <param name="deviceType">The Cisco device type that the registry is asked for.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	[InlineData("cisco_ioswlc")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	public void Registry_OfAHostThatAddedNoVendorDriver_ResolvesNoCiscoDeviceType(string deviceType)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		_provider = services.BuildServiceProvider();

		// Act
		DeviceDriverRegistry registry = _provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.False(registry.TryResolve(deviceType, out DeviceDriver? driver));
		Assert.Null(driver);
		Assert.False(registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform));
		Assert.Null(platform);
		Assert.False(registry.IsSupported(deviceType));
	}
}
