// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the way the default registry resolves the Cisco IOS device types to the IOS driver and to its platform description.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosRegistryResolutionTests
{
	/// <summary>
	/// Verifies that the default registry resolves the three device types of the family to the IOS driver, and that its platform accepts both login styles.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	[InlineData("cisco_ioswlc")]
	public void Registry_ResolvesTheDeviceTypesOfTheFamily(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool found = registry.TryResolve(deviceType, out DeviceDriver? driver);
		bool described = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.IsType<CiscoIosDriver>(driver);
		Assert.True(described);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform!.AcceptedLogins);
	}
}
