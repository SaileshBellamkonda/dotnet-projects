// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of what <see cref="DeviceConnectionResolver"/> does for a device type that is reached over a session protocol the library does not know: without a descriptor there is no default port, the credentials are not judged, and the
/// transport is named after the protocol.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceConnectionResolverCustomTransportTests : IDisposable
{
	private static readonly DeviceDriverRegistry _registry = MultiProtocolLinux.Registry();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	private static NetTillerOptions Options(Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions options = new() { Host = "default.example.com", DeviceType = CustomTransport.KEY };
		configure?.Invoke(options);
		return options;
	}

	private DeviceConnectionResolver Resolver(NetTillerOptions options, TransportDescriptor? transport = null) =>
		new(options, _registry, credentialProvider: null, _time, logger: null, outputParser: null, new NetTillerTelemetry(_meters, _time), transport: transport);

	/// <summary>
	/// Verifies that the device is resolved with the custom protocol, its name as the transport, and the port of the target or of the options.
	/// </summary>
	/// <param name="targetPort">The port of the target, or zero for none.</param>
	/// <param name="optionsPort">The port of the options, or zero for none.</param>
	/// <param name="expected">The port that is used.</param>
	[Theory]
	[InlineData(4000, 0, 4000)]
	[InlineData(4000, 5000, 4000)]
	[InlineData(0, 5000, 5000)]
	public void ResolveTarget_WithAPort_UsesItAndNamesTheTransportAfterTheProtocol(int targetPort, int optionsPort, int expected)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(o => o.Port = optionsPort == 0 ? null : optionsPort), CustomTransport.Protocol);
		DeviceTarget target = new("h.example.com", Port: targetPort == 0 ? null : targetPort, DeviceType: CustomTransport.KEY);

		// Act
		ResolvedDevice device = resolver.ResolveTarget(target);

		// Assert
		Assert.Equal(expected, device.Port);
		Assert.Same(CustomTransport.Protocol, device.Transport);
		Assert.Equal(CustomTransport.NAME, device.TransportName);
		Assert.Equal($"h.example.com:{expected}", device.Identity);
	}

	/// <summary>
	/// Verifies that without a port in the target or the options a custom protocol is refused before anything is opened, because the library knows no default port for it, with a message that names the settings and no value.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutAPort_Throws()
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(), CustomTransport.Protocol);

		// Act
		DeviceConnectionException exception = Assert.Throws<DeviceConnectionException>(() => resolver.ResolveTarget(new DeviceTarget("h.example.com", DeviceType: CustomTransport.KEY)));

		// Assert
		Assert.Equal("The device port is not configured, and the session protocol of this credential domain has no default port. Set DeviceTarget.Port or NetTillerOptions.Port.", exception.Message);
	}

	/// <summary>
	/// Verifies that a port outside the range is refused for a custom protocol like it is for the others.
	/// </summary>
	/// <param name="port">The port.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(65536)]
	public void ResolveTarget_WithAPortOutOfRange_Throws(int port)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(), CustomTransport.Protocol);

		// Act and Assert
		_ = Assert.Throws<DeviceConnectionException>(() => resolver.ResolveTarget(CustomTransport.Target(port)));
	}

	/// <summary>
	/// Verifies that the default ports of the first-party protocols are what they were, from a registry that also holds a custom protocol: the descriptor of the SSH-like protocol declares 22 and the Telnet-like one 23.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="telnet">Whether the credential domain selected the Telnet-like protocol; otherwise the SSH-like one.</param>
	/// <param name="expected">The default port.</param>
	[Theory]
	[InlineData("linux", false, 22)]
	[InlineData("cisco_ios", true, 23)]
	public void ResolveTarget_ForAFirstPartyProtocol_UsesTheDefaultPortOfTheDescriptor(string deviceType, bool telnet, int expected)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(), telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike());

		// Act
		ResolvedDevice device = resolver.ResolveTarget(new DeviceTarget("h.example.com", DeviceType: deviceType));

		// Assert
		Assert.Equal(expected, device.Port);
	}

	/// <summary>
	/// Verifies that no credential is judged for a custom protocol (the factory of the transport does that, and it knows what its protocol needs), and that whatever is configured is handed over as it is.
	/// </summary>
	/// <param name="withCredentials">Whether the options carry a user name and a password.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ResolveConnectionAsync_ForACustomProtocol_DoesNotJudgeTheCredentials(bool withCredentials)
	{
		// Arrange
		DeviceConnectionResolver resolver = Resolver(Options(o =>
		{
			if (withCredentials)
			{
				o.Username = "netops";
				o.Password = TestSessions.PASSWORD;
			}
		}), TransportDescriptor.ForCustom(CustomTransport.NAME));
		DeviceTarget target = CustomTransport.Target();

		// Act
		DeviceConnectionOptions connection = await resolver.ResolveConnectionAsync(resolver.ResolveTarget(target), target, Ct);

		// Assert
		Assert.Equal(CustomTransport.KEY, connection.DeviceType);
		Assert.Equal(4000, connection.Port);
		Assert.Equal(withCredentials ? "netops" : null, connection.Username);
		Assert.Equal(withCredentials ? TestSessions.PASSWORD : null, connection.Password);
	}

	/// <summary>
	/// Verifies that the credential rules come from the descriptor of the protocol of the domain in a registry that also holds a custom protocol: the descriptor of SSH and the one of Telnet judge a device type of their protocol as they did,
	/// and a descriptor that makes no statement leaves the same device types unjudged.
	/// </summary>
	[Fact]
	public async Task ResolveConnectionAsync_ForTheFirstPartyProtocols_JudgesTheCredentialsByTheDescriptor()
	{
		// Arrange
		DeviceConnectionResolver sshResolver = Resolver(Options(), TransportDescriptor.ForSshLike());
		DeviceConnectionResolver telnetResolver = Resolver(Options(), TransportDescriptor.ForTelnetLike());
		DeviceConnectionResolver unjudged = Resolver(Options(), TransportDescriptor.ForCustom(CustomTransport.NAME));
		DeviceTarget ssh = new("h.example.com", Port: 2222, DeviceType: "linux");
		DeviceTarget telnet = new("h.example.com", Port: 2222, DeviceType: "linux");

		// Act and Assert
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await sshResolver.ResolveConnectionAsync(sshResolver.ResolveTarget(ssh), ssh, Ct));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await telnetResolver.ResolveConnectionAsync(telnetResolver.ResolveTarget(telnet), telnet, Ct));
		_ = await unjudged.ResolveConnectionAsync(unjudged.ResolveTarget(ssh), ssh, Ct);
		_ = await unjudged.ResolveConnectionAsync(unjudged.ResolveTarget(telnet), telnet, Ct);
	}
}
