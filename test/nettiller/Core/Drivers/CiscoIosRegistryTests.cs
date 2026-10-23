// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the place of the Cisco IOS device types in the default registry.
/// </summary>
/// <remarks>
/// The test of the keys that carry a protocol, which reads the protocol check of the registry, is in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosRegistryTests
{
	/// <summary>
	/// Verifies that the keys of the family that carry a protocol are not registered, and that the family is judged by the protocol of the credential domain: either protocol is accepted for a base key.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios_telnet", false)]
	[InlineData("cisco_xe_telnet", false)]
	[InlineData("cisco_ioswlc_telnet", false)]
	[InlineData("cisco_ios_ssh", false)]
	[InlineData("cisco_xe_ssh", false)]
	[InlineData("cisco_ios", true)]
	[InlineData("cisco_xe", true)]
	[InlineData("cisco_ioswlc", true)]
	public void Registry_RegistersTheBaseKeysOfTheFamilyOnly(string deviceType, bool registered)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		Exception? ssh = Record.Exception(() => registry.RequireProtocol(deviceType, TransportDescriptor.ForSshLike()));
		Exception? telnet = Record.Exception(() => registry.RequireProtocol(deviceType, TransportDescriptor.ForTelnetLike()));

		// Assert
		Assert.Equal(registered, ssh is null);
		Assert.Equal(registered, telnet is null);
		Assert.Equal(registered, registry.IsSupported(deviceType));
	}
}
