// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests that <see cref="DeviceConnectionResolver"/> judges a target by the session protocol of its credential domain: the device type names a platform only, its platform has to accept the login style of the protocol, a
/// protocol is judged by that login style and never by its name, and a domain without a protocol is refused with a fixed text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceConnectionResolverProtocolTests : IDisposable
{
	private const string NO_PROTOCOL = "No session protocol is selected for this credential domain. Select one with the matching Use...Protocol verb on the NetTiller builder.";

	private const string NOT_SUPPORTED = "The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.";

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	private DeviceConnectionResolver Resolver(TransportDescriptor? transport, Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions options = new() { Host = "default.example.com", DeviceType = "cisco_ios", Username = "options-user", Password = "options-p4ss" };
		configure?.Invoke(options);
		return new DeviceConnectionResolver(options, AllDrivers.Registry, credentialProvider: null, _time, logger: null, outputParser: null, new NetTillerTelemetry(_meters, _time), transport: transport);
	}

	/// <summary>
	/// Verifies that a credential domain that selected no protocol is refused with the fixed text, also when the target names its port, and that the text quotes neither the device type nor the host.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutADescriptor_IsRefusedWithTheFixedText()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(transport: null);

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => resolver.ResolveTarget(new DeviceTarget("h.example.com", Port: 22)));

		// Assert
		Assert.Equal(NO_PROTOCOL, failure.Message);
	}

	/// <summary>
	/// Verifies that a domain without a protocol is told so and not about a port: the refusal comes before the port is looked at.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutADescriptorAndWithoutAPort_IsRefusedForTheProtocolNotThePort()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(transport: null);

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => resolver.ResolveTarget(new DeviceTarget("h.example.com")));

		// Assert
		Assert.Equal(NO_PROTOCOL, failure.Message);
	}

	/// <summary>
	/// Verifies that a device type that is not registered is reported as such, before the protocol of the domain is judged.
	/// </summary>
	/// <param name="withDescriptor">Whether the domain selected a protocol.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ResolveTarget_ForAnUnknownDeviceType_IsRefusedAsAnUnsupportedDeviceType(bool withDescriptor)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(withDescriptor ? TransportDescriptor.ForSshLike() : null);

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => resolver.ResolveTarget(new DeviceTarget("h.example.com", Port: 22, DeviceType: "no_such_platform")));

		// Assert
		Assert.Equal("Unsupported device type 'no_such_platform'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", failure.Message);
	}

	/// <summary>
	/// Verifies that a device type that carries a protocol suffix is an unsupported device type, whatever protocol the domain selected.
	/// </summary>
	/// <param name="deviceType">The device type with a suffix.</param>
	/// <param name="telnet">Whether the domain selected the Telnet-like protocol; otherwise the SSH-like one.</param>
	[Theory]
	[InlineData("cisco_ios_ssh", false)]
	[InlineData("cisco_ios_telnet", true)]
	[InlineData("linux_ssh", false)]
	[InlineData("huawei_telnet", true)]
	public void ResolveTarget_ForADeviceTypeWithAProtocolSuffix_IsRefusedAsAnUnsupportedDeviceType(string deviceType, bool telnet)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike());

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => resolver.ResolveTarget(new DeviceTarget("h.example.com", Port: 22, DeviceType: deviceType)));

		// Assert
		Assert.Equal($"Unsupported device type '{deviceType}'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", failure.Message);
	}

	/// <summary>
	/// Verifies that a platform that does not accept the login style of the protocol of the domain is refused with the fixed text, which names neither the device type nor the protocol, and that the same device types resolve over the
	/// protocol whose login style they accept.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="telnet">Whether the domain selected the Telnet-like protocol, which logs in with a dialog; otherwise the SSH-like one, which authenticates in the transport.</param>
	/// <param name="supported">Whether the platform accepts the login style of that protocol.</param>
	[Theory]
	[InlineData("linux", true, false)]
	[InlineData("linux", false, true)]
	[InlineData("cisco_asa", true, false)]
	[InlineData("mikrotik_routeros", true, false)]
	[InlineData("cisco_ios", true, true)]
	[InlineData("cisco_ios", false, true)]
	[InlineData("cisco_xe", true, true)]
	[InlineData("juniper", true, true)]
	[InlineData("huawei_vrp", true, true)]
	[InlineData("terminal_server", true, true)]
	[InlineData("terminal_server", false, true)]
	public void ResolveTarget_FollowsTheLoginStylesThePlatformAccepts(string deviceType, bool telnet, bool supported)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike());
		DeviceTarget target = new("h.example.com", DeviceType: deviceType);

		// Act
		Exception? failure = Record.Exception(() => resolver.ResolveTarget(target));

		// Assert
		if (supported)
		{
			Assert.Null(failure);
		}
		else
		{
			Assert.Equal(NOT_SUPPORTED, Assert.IsType<DeviceUnsupportedException>(failure).Message);
		}
	}

	/// <summary>
	/// Verifies that a base device type follows the protocol of the domain: the port is the default of that protocol and the device carries the descriptor.
	/// </summary>
	[Fact]
	public void ResolveTarget_ForABaseDeviceTypeInATelnetDomain_ConnectsOverTelnet()
	{
		// Arrange
		TransportDescriptor telnet = TransportDescriptor.ForTelnetLike();
		DeviceConnectionResolver resolver = Resolver(telnet);

		// Act
		ResolvedDevice device = resolver.ResolveTarget(new DeviceTarget("h.example.com", DeviceType: "cisco_ios"));

		// Assert
		Assert.Equal("cisco_ios", device.DeviceType);
		Assert.Equal("telnet", device.TransportName);
		Assert.Same(telnet, device.Transport);
		Assert.Equal(23, device.Port);
	}

	/// <summary>
	/// Verifies that a protocol of a name of its own is judged by the login style it declares and not by its name: it is accepted by the platforms that accept that login style, whichever protocol it is called after, and refused by
	/// the others with the fixed text.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="name">The name of the protocol.</param>
	/// <param name="login">The login style of the protocol.</param>
	/// <param name="supported">Whether the platform accepts that login style.</param>
	[Theory]
	[InlineData("cisco_ios", "replay", TransportLoginStyle.InBandDialog, true)]
	[InlineData("cisco_ios", "replay", TransportLoginStyle.TransportAuthenticated, true)]
	[InlineData("linux", "replay", TransportLoginStyle.TransportAuthenticated, true)]
	[InlineData("linux", "replay", TransportLoginStyle.InBandDialog, false)]
	[InlineData("linux", "telnet", TransportLoginStyle.TransportAuthenticated, true)]
	[InlineData("linux", "ssh", TransportLoginStyle.InBandDialog, false)]
	[InlineData("cisco_asa", "telnet", TransportLoginStyle.InBandDialog, false)]
	[InlineData("huawei_vrpv8", "ssh", TransportLoginStyle.InBandDialog, false)]
	public void ResolveTarget_WithACustomProtocol_JudgesItByItsLoginStyleAndNotByItsName(string deviceType, string name, TransportLoginStyle login, bool supported)
	{
		// Arrange
		TransportDescriptor protocol = TransportDescriptor.ForCustom(name) with { Login = login, DefaultPort = 9000 };
		DeviceConnectionResolver resolver = Resolver(protocol);

		// Act
		Exception? failure = Record.Exception(() => resolver.ResolveTarget(new DeviceTarget("h.example.com", DeviceType: deviceType)));

		// Assert
		if (supported)
		{
			Assert.Null(failure);
		}
		else
		{
			Assert.Equal(NOT_SUPPORTED, Assert.IsType<DeviceUnsupportedException>(failure).Message);
		}
	}
}
