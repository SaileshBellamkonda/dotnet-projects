// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Tests that the built-in registry is keyed by base device type only: the name and the aliases of each platform, no key that carries a protocol, no driver class for a protocol, and a device type with a protocol suffix
/// is an unsupported device type like any other name that is not registered.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProtocolKeyRegistryTests
{
	/// <summary>
	/// Verifies that one Huawei registration serves the name and the alias, and that the platform accepts both login styles.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	public void Resolve_ForHuawei_ReturnsTheOneDriverThatAcceptsBothLoginStyles(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver driver = registry.Resolve(deviceType);
		bool found = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);

		// Assert
		// The driver type is internal to the Huawei package: it is named, with the assembly that defines it.
		Assert.Equal("HuaweiDriver", driver.GetType().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Huawei", driver.GetType().Assembly.GetName().Name);
		Assert.True(found);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform!.AcceptedLogins);
	}

	/// <summary>
	/// Verifies that a base key with a protocol suffix is an unsupported device type in every lookup of the registry.
	/// </summary>
	/// <param name="deviceType">The device type with a protocol suffix.</param>
	[Theory]
	[InlineData("cisco_ios_ssh")]
	[InlineData("cisco_ios_telnet")]
	[InlineData("linux_ssh")]
	[InlineData("linux_telnet")]
	[InlineData("huawei_telnet")]
	[InlineData("juniper_telnet")]
	[InlineData("terminal_server_ssh")]
	[InlineData("generic_telnet")]
	[InlineData("cisco_xe_ssh")]
	[InlineData("cisco_ios_ssh_ssh")]
	[InlineData("cisco_ios_telnet_ssh")]
	[InlineData("CISCO_IOS_SSH")]
	public void Lookups_ForADeviceTypeWithAProtocolSuffix_FindNothing(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool supported = registry.IsSupported(deviceType);
		bool resolved = registry.TryResolve(deviceType, out DeviceDriver? driver);
		bool platformFound = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve(deviceType));

		// Assert
		Assert.False(supported);
		Assert.False(resolved);
		Assert.Null(driver);
		Assert.False(platformFound);
		Assert.Null(platform);
		Assert.Equal($"Unsupported device type '{deviceType}'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", failure.Message);
	}

	/// <summary>
	/// Verifies that a registry a host builds holds exactly the keys it is given: a name that ends in a protocol suffix is a name like any other and is not derived from, or cut to, another key.
	/// </summary>
	[Fact]
	public void Add_RegistersExactlyTheGivenKey()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = DeviceDriverRegistry.CreateEmptyBuilder();

		// Act
		DeviceDriverRegistry registry = builder.Add("acme_os", static () => new TerminalServerDriver()).Add("acme_os_ssh", static () => new TerminalServerDriver()).Build();

		// Assert
		Assert.Equal(["acme_os", "acme_os_ssh"], registry.DeviceTypes);
		Assert.False(registry.IsSupported("acme_os_telnet"));
	}
}
