// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of how <see cref="DeviceSessionFactory"/> serves a device type whose descriptor lists a session protocol the library does not know: the factory of that name is used, with nothing set for it, and the
/// refusal says that no transport is registered when there is no such factory.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionFactoryCustomTransportTests
{
	private static readonly DeviceDriverRegistry _registry = CustomTransport.Registry();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly ManualTimeProvider _time = new();

	private ScriptedTransportFactory Factory(string name) => new(name, _time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };

	private DeviceConnectionOptions Options(string deviceType = CustomTransport.KEY, int port = 4000) =>
		new()
		{
			Host = "device.example.com",
			Port = port,
			DeviceType = deviceType,
			Transport = deviceType == CustomTransport.KEY ? CustomTransport.Protocol : TransportDescriptor.ForSshLike(),
			TimeProvider = _time,
			DriverRegistry = _registry,
			OnSessionCloseAbandoned = static _ => { },
		};

	/// <summary>
	/// Verifies that the factory that is named like the key of the protocol opens the session, that the request carries the port, and that the session reports the key of the custom protocol,
	/// which is what a capability provider sees.
	/// </summary>
	[Fact]
	public async Task ConnectAsync_ForACustomProtocol_UsesTheFactoryOfThatName()
	{
		// Arrange
		ScriptedTransportFactory custom = Factory(CustomTransport.NAME);
		ScriptedTransportFactory ssh = Factory(TestProtocols.SSH);
		DeviceSessionFactory factory = new([ssh, custom]);

		// Act
		await using DeviceSession session = await factory.ConnectAsync(Options(), Ct);

		// Assert
		DeviceTransportRequest request = Assert.Single(custom.Requests);
		Assert.Equal(4000, request.Port);
		Assert.Equal(CustomTransport.KEY, request.DeviceType);
		Assert.True(request.OpenShell);
		Assert.Empty(ssh.Requests);
		Assert.Equal(CustomTransport.NAME, session.Protocol.Key);
		Assert.True(session.Transport.IsAlive);
	}

	/// <summary>
	/// Verifies that a session over a custom protocol logs in like a shell session does (no login dialog runs for it), and runs commands.
	/// </summary>
	[Fact]
	public async Task ConnectAsync_ForACustomProtocol_RunsTheShellLoginAndCommands()
	{
		// Arrange
		ScriptedTransportFactory custom = Factory(CustomTransport.NAME);
		DeviceSessionFactory factory = new([custom]);

		// Act
		await using DeviceSession session = await factory.ConnectAsync(Options(), Ct);
		CommandResult result = await session.SendCommandAsync("uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the protocol of the session is the SSH one for an SSH device type.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="transport">The name of the transport factory that serves it.</param>
	[Theory]
	[InlineData("linux", TestProtocols.SSH)]
	public async Task ConnectAsync_ForASshDeviceType_ReportsTheSshProtocol(string deviceType, string transport)
	{
		// Arrange
		ScriptedTransportFactory ssh = Factory(transport);
		DeviceSessionFactory factory = new([ssh]);

		// Act
		await using DeviceSession session = await factory.ConnectAsync(Options(deviceType, port: 22), Ct);

		// Assert
		Assert.Equal("ssh", session.Protocol.Key);
	}

	/// <summary>
	/// Verifies that a custom protocol that no factory is registered for is refused with the fixed message that says no transport is registered.
	/// </summary>
	[Fact]
	public async Task ConnectAsync_ForACustomProtocolWithoutAFactory_ThrowsTheMissingMessage()
	{
		// Arrange
		DeviceSessionFactory factory = new([Factory("another")]);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => factory.ConnectAsync(Options(), Ct));

		// Assert
		Assert.Equal(DeviceTransportFactoryResolver.MISSING, failure.Message);
	}

	/// <summary>
	/// Verifies that the capability context of a session over a custom protocol carries the descriptor of that protocol, so a provider can tell the connection it serves, and that the file channel is found only through a provider that serves it:
	/// the provider for the custom protocol is used, and one for another protocol declines.
	/// </summary>
	[Fact]
	public async Task TheFileChannel_OfASessionOverACustomProtocol_IsFoundThroughAProviderThatServesTheProtocol()
	{
		// Arrange
		ScriptedTransportFactory custom = Factory(CustomTransport.NAME);
		DeviceSessionFactory factory = new([custom]);
		ScriptedFileTransferProvider channel = new();
		await using DeviceSession session = await factory.ConnectAsync(Options(), Ct);

		// Act
		IFileTransferProvider found = await FileTransferProviders.ResolveAsync([new KeyProvider(TestProtocols.TELNET, new ScriptedFileTransferProvider()), new KeyProvider(CustomTransport.NAME, channel)], session, Ct);
		DeviceUnsupportedException declined = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await FileTransferProviders.ResolveAsync([new KeyProvider(TestProtocols.SSH, channel)], session, Ct));
		DeviceCapabilityContext context = new SessionCapabilityContext(session);

		// Assert
		Assert.Same(channel, found);
		Assert.Contains("offers no file channel", declined.Message, StringComparison.Ordinal);
		Assert.Equal(CustomTransport.NAME, context.Transport.Key);
		Assert.Equal(CustomTransport.KEY, context.DeviceType);
	}

	/// <summary>
	/// Verifies that a connection without a shell over a custom protocol asks the factory of the protocol for one and carries the descriptor, so the file channel of a transport plug-in can be found for it.
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_ForACustomProtocol_AsksTheFactoryOfThatNameForAConnectionWithoutAShell()
	{
		// Arrange
		ScriptedTransportFactory custom = Factory(CustomTransport.NAME);
		DeviceSessionFactory factory = new([custom]);

		// Act
		await using DeviceFileConnection connection = await factory.ConnectFileChannelAsync(Options(), Ct);

		// Assert
		Assert.False(Assert.Single(custom.Requests).OpenShell);
		Assert.Equal(CustomTransport.NAME, connection.Protocol.Key);
		Assert.Equal(CustomTransport.KEY, connection.DeviceType);
	}

	private sealed class KeyProvider(string key, IFileTransferProvider provider) : IDeviceCapabilityProvider<IFileTransferProvider>
	{
		public ValueTask<IFileTransferProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IFileTransferProvider?>(context.Transport.Key == key ? provider : null);
	}
}
