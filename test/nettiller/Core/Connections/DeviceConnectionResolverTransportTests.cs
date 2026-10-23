// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the descriptor of the session protocol that <see cref="DeviceConnectionResolver"/> carries: the resolver reads the descriptor of the protocol its credential domain selected, puts it on the device it resolves and on
/// the options of the connection; a domain that selected none is refused (see <see cref="DeviceConnectionResolverProtocolTests"/>).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceConnectionResolverTransportTests : IDisposable
{
	private static readonly DeviceTarget _target = new("device.example.com", Port: 2222, DeviceType: "linux");

	private static readonly DeviceTarget _portless = new("device.example.com", DeviceType: "linux");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	private DeviceConnectionResolver Resolver(TransportDescriptor? transport, int? optionsPort = null) =>
		new(
			new NetTillerOptions { DeviceType = "linux", Username = "options-user", Password = "options-p4ss", Port = optionsPort },
			MultiProtocolLinux.Registry(),
			credentialProvider: null,
			_time,
			logger: null,
			outputParser: null,
			new NetTillerTelemetry(_meters, _time),
			transport: transport);

	/// <summary>
	/// Verifies that the device a target resolves to carries the descriptor of the protocol of the credential domain.
	/// </summary>
	[Fact]
	public void ResolveTarget_CarriesTheDescriptorOfTheActiveProtocol()
	{
		// Arrange
		TransportDescriptor descriptor = TransportDescriptor.ForSshLike();
		DeviceConnectionResolver resolver = Resolver(descriptor);

		// Act
		ResolvedDevice device = resolver.ResolveTarget(_target);

		// Assert
		Assert.Same(descriptor, device.Transport);
	}

	/// <summary>
	/// Verifies that the options of the connection carry the descriptor of the device they were resolved from.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_StampsTheDescriptorOnTheConnectionOptions()
	{
		// Arrange
		TransportDescriptor descriptor = TransportDescriptor.ForSshLike();
		DeviceConnectionResolver resolver = Resolver(descriptor);

		// Act
		DeviceConnectionOptions connection = await resolver.ResolveConnectionAsync(resolver.ResolveTarget(_target), _target, Ct);

		// Assert
		Assert.Same(descriptor, connection.Transport);
	}

	/// <summary>
	/// Verifies that resolvers of different credential domains keep the descriptor of their own: the descriptor of one domain never reaches the device of another.
	/// </summary>
	[Fact]
	public void ResolveTarget_InTwoDomains_CarriesEachDomainsOwnDescriptor()
	{
		// Arrange
		TransportDescriptor ssh = TransportDescriptor.ForSshLike();
		TransportDescriptor telnet = TransportDescriptor.ForTelnetLike();
		DeviceConnectionResolver first = Resolver(ssh);
		DeviceConnectionResolver second = Resolver(telnet);

		// Act
		ResolvedDevice fromFirst = first.ResolveTarget(_target);
		ResolvedDevice fromSecond = second.ResolveTarget(_target);

		// Assert
		Assert.Same(ssh, fromFirst.Transport);
		Assert.Same(telnet, fromSecond.Transport);
	}

	/// <summary>
	/// Verifies that a target and options without a port get the default port that the descriptor of the protocol of the credential domain declares, whatever the transport kind of the device type is.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutAPort_UsesTheDefaultPortOfTheDescriptor()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(TransportDescriptor.ForCustom(CustomTransport.NAME) with { DefaultPort = 4000 });

		// Act
		ResolvedDevice device = resolver.ResolveTarget(_portless);

		// Assert
		Assert.Equal(4000, device.Port);
		Assert.Equal("device.example.com:4000", device.Identity);
	}

	/// <summary>
	/// Verifies that the port of the target and the port of the options win over the default port of the descriptor, in that order.
	/// </summary>
	/// <param name="targetPort">The port of the target, or zero for none.</param>
	/// <param name="optionsPort">The port of the options, or zero for none.</param>
	/// <param name="expected">The port that is used.</param>
	[Theory]
	[InlineData(2222, 0, 2222)]
	[InlineData(2222, 3333, 2222)]
	[InlineData(0, 3333, 3333)]
	public void ResolveTarget_WithAPort_IgnoresTheDefaultPortOfTheDescriptor(int targetPort, int optionsPort, int expected)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(TransportDescriptor.ForCustom(CustomTransport.NAME) with { DefaultPort = 4000 }, optionsPort == 0 ? null : optionsPort);
		DeviceTarget target = _portless with { Port = targetPort == 0 ? null : targetPort };

		// Act
		ResolvedDevice device = resolver.ResolveTarget(target);

		// Assert
		Assert.Equal(expected, device.Port);
	}

	/// <summary>
	/// Verifies that the default port is the one of the descriptor of the domain and not one that follows from the device type: the SSH-like and the Telnet-like descriptors declare 22 and 23, and a device type gets the port of the protocol of the domain.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="telnet">Whether the domain selected the Telnet-like protocol.</param>
	/// <param name="expected">The default port.</param>
	[Theory]
	[InlineData("linux", false, 22)]
	[InlineData("linux", true, 23)]
	[InlineData("cisco_ios", false, 22)]
	[InlineData("cisco_ios", true, 23)]
	public void ResolveTarget_WithoutAPort_FollowsTheDescriptorOfTheDomainNotTheKindOfTheDeviceType(string deviceType, bool telnet, int expected)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike());

		// Act
		ResolvedDevice device = resolver.ResolveTarget(_portless with { DeviceType = deviceType });

		// Assert
		Assert.Equal(expected, device.Port);
	}

	/// <summary>
	/// Verifies that a protocol that declares no default port is refused when no port is given, with a fixed message that names the settings and no protocol.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutAPortAndWithoutADefaultPort_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(TransportDescriptor.ForCustom(CustomTransport.NAME));

		// Act
		DeviceConnectionException exception = Assert.Throws<DeviceConnectionException>(() => resolver.ResolveTarget(_portless));

		// Assert
		Assert.Equal("The device port is not configured, and the session protocol of this credential domain has no default port. Set DeviceTarget.Port or NetTillerOptions.Port.", exception.Message);
	}
}
