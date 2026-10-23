// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the connection that carries the file channel and no shell: what <see cref="DeviceSessionFactory.ConnectFileChannelAsync"/> asks the transport layer for, which device types it refuses,
/// and how <see cref="DeviceFileConnection"/> closes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection under test owns the transport and closes it; the tests count the closes.")]
public sealed class DeviceSessionFactoryFileConnectionTests
{
	private static readonly DeviceDriverRegistry _registry = MultiProtocolLinux.Registry();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly ManualTimeProvider _time = new();

	private DeviceConnectionOptions Options(string deviceType = "cisco_ios", int port = 2222, TimeSpan? connectionTimeout = null, Action<string>? onAbandoned = null, TransportDescriptor? protocol = null) =>
		new()
		{
			Host = "device.example.com",
			Port = port,
			DeviceType = deviceType,
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivateKey = "key-text",
			PrivateKeyPath = "/keys/id",
			PrivateKeyPassphrase = "key-pass",
			ConnectionTimeout = connectionTimeout ?? TimeSpan.FromSeconds(5),
			SessionCloseTimeout = TimeSpan.FromSeconds(6),
			MaxBufferedOutputLength = 4321,
			TimeProvider = _time,
			DriverRegistry = _registry,
			Transport = protocol ?? TransportDescriptor.ForSshLike(),
			OnSessionCloseAbandoned = onAbandoned,
		};

	/// <summary>
	/// Verifies that the transport layer is asked for a connection without a shell, with the endpoint, the credentials, the timeouts and the limits of the connection options, and that nothing is typed
	/// on the connection (no login, no prompt, no setup).
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_AsksForAConnectionWithoutAShellWithTheSameRequestAsASession()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		DeviceSessionFactory factory = new([ssh]);
		DeviceConnectionOptions options = Options("linux");

		// Act
		await using DeviceFileConnection connection = await factory.ConnectFileChannelAsync(options, Ct);
		await using DeviceSession session = await factory.ConnectAsync(options, Ct);

		// Assert
		Assert.Equal(2, ssh.Requests.Count);
		DeviceTransportRequest file = ssh.Requests[0];
		DeviceTransportRequest shell = ssh.Requests[1];
		Assert.False(file.OpenShell);
		Assert.True(shell.OpenShell);
		Assert.Equal(
			(shell.Host, shell.Port, shell.DeviceType, shell.Username, shell.Password, shell.PrivateKey, shell.PrivateKeyPath, shell.PrivateKeyPassphrase, shell.ConnectionTimeout, shell.SessionCloseTimeout, shell.MaxBufferedOutputLength, shell.TimeProvider),
			(file.Host, file.Port, file.DeviceType, file.Username, file.Password, file.PrivateKey, file.PrivateKeyPath, file.PrivateKeyPassphrase, file.ConnectionTimeout, file.SessionCloseTimeout, file.MaxBufferedOutputLength, file.TimeProvider));
		Assert.Equal("linux", connection.DeviceType);
		Assert.Equal("ssh", connection.Protocol.Key);
		Assert.NotNull(connection.Transport);
		Assert.Empty(ssh.Transports[0].Writes);
	}

	/// <summary>
	/// Verifies that a session protocol that has no connection without a shell (the Telnet-like descriptor) is refused before the transport layer is asked.
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_OverTheTelnetProtocol_ThrowsUnsupportedWithoutOpeningAnything()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		ScriptedTransportFactory telnet = new(TestProtocols.TELNET, _time);
		DeviceSessionFactory factory = new([ssh, telnet]);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => factory.ConnectFileChannelAsync(Options("linux", protocol: TransportDescriptor.ForTelnetLike()), Ct));

		// Assert
		Assert.Equal("A connection without a shell is not available over the session protocol of this credential domain. Select a protocol that offers one with the matching Use...Protocol verb.", failure.Message);
		Assert.Empty(ssh.Requests);
		Assert.Empty(telnet.Requests);
	}

	/// <summary>
	/// Verifies that a request that is not valid, an unregistered device type, and a missing argument are refused before the transport layer is called.
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_RefusesWhatConnectAsyncRefuses_BeforeCallingTheFactory()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		DeviceSessionFactory factory = new([ssh]);

		// Act
		DeviceConnectionException invalid = await Assert.ThrowsAsync<DeviceConnectionException>(() => factory.ConnectFileChannelAsync(Options(port: 0), Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => factory.ConnectFileChannelAsync(Options("no_such_os"), Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => factory.ConnectFileChannelAsync(null!, Ct));

		// Assert
		Assert.StartsWith("The connection request is not valid: ", invalid.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, invalid.Message, StringComparison.Ordinal);
		Assert.Empty(ssh.Requests);
	}

	/// <summary>
	/// Verifies that a failure of the transport layer reaches the caller as it is and leaves nothing behind.
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_WhenTheTransportFactoryFails_ThrowsItsFailure()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		ssh.FailNext(new DeviceAuthenticationException("refused"));
		DeviceSessionFactory factory = new([ssh]);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => factory.ConnectFileChannelAsync(Options(), Ct));

		// Assert
		Assert.Equal("refused", failure.Message);
		Assert.Empty(ssh.Transports);
	}

	/// <summary>
	/// Verifies that the session factory a client gets from the container opens the connection without a shell in the default domain and in a keyed domain, so a transfer never falls back to a second session
	/// there; and that a replacement the application registers serves every domain as it is.
	/// </summary>
	[Fact]
	public void TheSessionFactoriesOfTheContainer_CanOpenAFileConnection_InEveryDomain_UnlessTheApplicationReplacesThem()
	{
		// Arrange
		ServiceCollection standard = new();
		_ = standard.AddNetTiller().UseSshProtocol();
		_ = standard.AddNetTiller(serviceKey: "lab").UseSshProtocol();
		ServiceCollection replaced = new();
		_ = replaced.AddSingleton<IDeviceSessionFactory>(new SessionsOnly());
		_ = replaced.AddNetTiller().UseSshProtocol();
		_ = replaced.AddNetTiller(serviceKey: "lab").UseSshProtocol();

		// Act
		using ServiceProvider standardProvider = standard.BuildServiceProvider();
		using ServiceProvider replacedProvider = replaced.BuildServiceProvider();

		// Assert
		Assert.IsType<DeviceSessionFactory>(standardProvider.GetRequiredService<IDeviceSessionFactory>());
		Assert.IsType<DeviceSessionFactory>(standardProvider.GetRequiredKeyedService<IDeviceSessionFactory>("lab"));
		Assert.IsAssignableFrom<IDeviceFileConnectionFactory>(standardProvider.GetRequiredService<IDeviceSessionFactory>());
		Assert.IsAssignableFrom<IDeviceFileConnectionFactory>(standardProvider.GetRequiredKeyedService<IDeviceSessionFactory>("lab"));
		Assert.IsType<SessionsOnly>(replacedProvider.GetRequiredService<IDeviceSessionFactory>());
		Assert.IsType<SessionsOnly>(replacedProvider.GetRequiredKeyedService<IDeviceSessionFactory>("lab"));
	}

	/// <summary>
	/// Verifies that closing the connection closes its transport once, however often it is closed.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_ClosesTheTransportOnce()
	{
		// Arrange
		ControlledCloseTransport transport = new(new IosFileDevice().Attach(_time), CloseBehavior.Complete);
		DeviceFileConnection connection = DeviceFileConnection.ForTransport(transport, Options(), TransportDescriptor.ForSshLike());

		// Act
		await connection.DisposeAsync();
		await connection.DisposeAsync();

		// Assert
		Assert.Equal(1, transport.DisposeCalls);
		Assert.Equal(0, transport.AbortCalls);
	}

	/// <summary>
	/// Verifies that a close that does not finish within the close limit is abandoned and reported, the transport is aborted so that the connection does not stay open, and the caller is released.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCloseHangs_AbandonsItAfterTheLimitAndAbortsTheTransport()
	{
		// Arrange
		List<string> abandoned = [];
		ControlledCloseTransport transport = new(new IosFileDevice().Attach(_time), CloseBehavior.Hang);
		DeviceFileConnection connection = DeviceFileConnection.ForTransport(transport, Options(onAbandoned: abandoned.Add), TransportDescriptor.ForSshLike());

		// Act
		Task close = connection.DisposeAsync().AsTask();
		await _time.AdvanceUntilCompletedAsync(close, TimeSpan.FromSeconds(1));
		await close;

		// Assert
		Assert.Equal(["cisco_ios"], abandoned);
		Assert.Equal(1, transport.AbortCalls);
		transport.CompleteClose();
	}

	/// <summary>
	/// Verifies that a transport whose close throws does not make the disposal throw.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCloseThrows_DoesNotThrow()
	{
		// Arrange
		ControlledCloseTransport transport = new(new IosFileDevice().Attach(_time), CloseBehavior.Throw);
		DeviceFileConnection connection = DeviceFileConnection.ForTransport(transport, Options(), TransportDescriptor.ForSshLike());

		// Act
		Exception? failure = await Record.ExceptionAsync(async () => await connection.DisposeAsync());

		// Assert
		Assert.Null(failure);
		Assert.Equal(1, transport.DisposeCalls);
	}

	/// <summary>
	/// Verifies that a connection made of a session closes the session, and that its arguments are checked.
	/// </summary>
	[Fact]
	public async Task ForSession_ClosesTheSession_AndTheFactoriesCheckTheirArguments()
	{
		// Arrange
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", new IosFileDevice().Attach(_time), _time);
		DeviceFileConnection connection = DeviceFileConnection.ForSession(session);

		// Act
		await connection.DisposeAsync();

		// Assert
		Assert.False(session.IsAlive);
		Assert.Same(session.Transport, connection.Transport);
		Assert.Same(session.Protocol, connection.Protocol);
		_ = Assert.Throws<ArgumentNullException>(() => DeviceFileConnection.ForSession(null!));
		_ = Assert.Throws<ArgumentNullException>(() => DeviceFileConnection.ForTransport(null!, Options(), TransportDescriptor.ForSshLike()));
		_ = Assert.Throws<ArgumentNullException>(() => DeviceFileConnection.ForTransport(new IosFileDevice().Attach(_time), null!, TransportDescriptor.ForSshLike()));
		_ = Assert.Throws<ArgumentNullException>(() => DeviceFileConnection.ForTransport(new IosFileDevice().Attach(_time), Options(), null!));
	}


	private sealed class SessionsOnly : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => throw new InvalidOperationException("No session is opened here.");
	}
}
