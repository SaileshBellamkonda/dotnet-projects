// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that a session aborts its transport (<see cref="IAbortableTransport"/>) when it gives up on something: an operation that ends abnormally, a preparation that fails, a close that
/// does not finish in time. The abort happens at most once, never on a clean close or for a failure the session judged from a complete reply, and a transport whose abort throws cannot disturb the session.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionAbortTests
{
	private static readonly TimeSpan _closeTimeout = TimeSpan.FromSeconds(10);

	// Real-clock bound for every wait that depends on the fake clock: a refused open or a close that nobody can time out then fails the test instead of hanging it.
	private static readonly TimeSpan _realWait = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _time = new();

	private readonly CapturingLogger _logger = new();

	private readonly List<string> _abandoned = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private DeviceConnectionOptions Options(string deviceType = "linux") => new()
	{
		Host = "device.example.com",
		DriverRegistry = AllDrivers.Registry,
		Port = 2222,
		DeviceType = deviceType,
		Transport = TransportDescriptor.ForSshLike(),
		Username = "netops",
		Password = TestSessions.PASSWORD,
		TimeProvider = _time,
		Logger = _logger,
		SessionCloseTimeout = _closeTimeout,
		OnSessionCloseAbandoned = _abandoned.Add,
	};

	private ControlledCloseSessionFactory NewFactory(CloseBehavior behavior = CloseBehavior.Complete, Action<LinuxShellScript>? configure = null) =>
		new(_time, _ => behavior) { ConfigureLinux = configure };

	private static async Task<(DeviceSession Session, ControlledCloseTransport Transport)> OpenAsync(ControlledCloseSessionFactory factory, DeviceConnectionOptions options)
	{
		Task<DeviceSession> open = factory.ConnectAsync(options, Ct);
		DeviceSession session;
		try
		{
			session = await open.WaitAsync(_realWait, Ct);
		}
		catch (TimeoutException)
		{
			Assert.Fail("The open did not finish: a refused open waits for a close that only the fake clock can time out, so the options carry no usable driver registry.");
			throw;
		}

		return (session, factory.Transports[0]);
	}

	#region Operations that end abnormally

	/// <summary>
	/// Verifies that a command cancelled while the session waits for its reply makes the session abort the transport once, and that the caller sees the cancellation.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenCancelledMidCommand_AbortsTheTransportOnce()
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport) = await OpenAsync(NewFactory(), Options());
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		_ = transport.Inner.OnRegex("^slow\n$", _ =>
		{
			cancellation.Cancel();
			return [];
		});
		Assert.Equal(0, transport.AbortCalls);

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendCommandAsync("slow", cancellationToken: cancellation.Token));
		int writes = transport.Inner.Writes.Count;
		await session.DisposeAsync();

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(writes, transport.Inner.Writes.Count);
		Assert.Equal(1, transport.DisposeCalls);
	}

	/// <summary>
	/// Verifies that a transport whose abort throws cannot change the failure the caller sees: the cancellation still reaches the caller, and nothing worse than a Debug entry is logged.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenCancelledAndTheAbortThrows_StillThrowsTheCancellation()
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport) = await OpenAsync(NewFactory(), Options());
		transport.AbortThrows = true;
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		_ = transport.Inner.OnRegex("^slow\n$", _ =>
		{
			cancellation.Cancel();
			return [];
		});

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendCommandAsync("slow", cancellationToken: cancellation.Token));
		await session.DisposeAsync();

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.False(session.IsShellStateKnown);
		Assert.DoesNotContain(_logger.Entries, static entry => entry.Level >= LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that a read that times out makes the session abort the transport once, and that closing the poisoned session writes nothing to the device.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheReadTimesOut_AbortsTheTransportOnce()
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport) = await OpenAsync(NewFactory(), Options());
		_ = transport.Inner.On("hang\n", "hang\r\n");

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("hang", cancellationToken: Ct));
		int writes = transport.Inner.Writes.Count;
		await session.DisposeAsync();

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(writes, transport.Inner.Writes.Count);
		Assert.Equal(1, transport.DisposeCalls);
	}

	/// <summary>
	/// Verifies that a command whose output passes the output limit makes the session abort the transport once.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheOutputLimitIsHit_AbortsTheTransportOnce()
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport) = await OpenAsync(NewFactory(configure: static script => script.Outputs["big"] = [new string('x', 500)]), Options());

		// Act
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendCommandAsync("big", new CommandOptions { MaxBufferedOutputLength = 100 }, Ct));
		await session.DisposeAsync();

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a preparation that fails half way makes the session abort the transport once, close it, and report the failure.
	/// </summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session takes ownership of the transport and disposes it.")]
	public async Task CreateAsync_WhenThePreparationFails_AbortsAndClosesTheTransport()
	{
		// Arrange
		ScriptedDeviceTransport silent = new(_time, "linux01:~$ ");
		_ = silent.OnRegex(".*", _ => []);
		ControlledCloseTransport transport = new(silent, CloseBehavior.Complete);

		// Act
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => DeviceSession.CreateAsync(transport, Options(), Ct));

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.Equal(1, transport.DisposeCalls);
	}

	#endregion

	#region Failures that leave the shell at a prompt

	/// <summary>
	/// Verifies that a line the device rejected, which the session judged from a complete reply, leaves the shell state known and aborts nothing.
	/// </summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session takes ownership of the transport and disposes it.")]
	public async Task SendConfigAsync_WhenALineIsRejected_DoesNotAbortTheTransport()
	{
		// Arrange
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos();
		ModalDevice device = new(_time, PlatformMode.Enable);
		ControlledCloseTransport transport = new(device.Transport, CloseBehavior.Complete);
		DeviceConnectionOptions options = TestSessions.Options(descriptor.Name, _time, driverRegistry: DescriptorDriver.RegistryOf(descriptor));
		DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["hostname lab", "bad line"], cancellationToken: Ct));
		bool known = session.IsShellStateKnown;
		await session.DisposeAsync();

		// Assert
		Assert.True(known);
		Assert.Equal(0, transport.AbortCalls);
		Assert.Equal(1, transport.DisposeCalls);
	}

	/// <summary>
	/// Verifies that a command the session refused before it wrote anything leaves the shell state known and aborts nothing.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithALineBreak_DoesNotAbortTheTransport()
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport) = await OpenAsync(NewFactory(), Options());

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => session.SendCommandAsync("one\ntwo", cancellationToken: Ct));
		bool known = session.IsShellStateKnown;
		await session.DisposeAsync();

		// Assert
		Assert.True(known);
		Assert.Equal(0, transport.AbortCalls);
	}

	/// <summary>
	/// Verifies that a failure a caller reports marks the session but leaves the connection alone, so the caller can still run a cleanup on the session, and that closing it afterwards aborts nothing.
	/// </summary>
	[Fact]
	public async Task NoteOperationFailure_FromTheCaller_MarksTheSessionWithoutAbortingTheTransport()
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport) = await OpenAsync(NewFactory(configure: static script => script.Outputs["hostname"] = ["linux01"]), Options());

		// Act
		session.NoteOperationFailure(new IOException("reported by the caller"));
		CommandResult cleanup = await session.SendCommandAsync("hostname", cancellationToken: Ct);
		await session.DisposeAsync();

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.Contains("linux01", cleanup.Output, StringComparison.Ordinal);
		Assert.Equal(0, transport.AbortCalls);
		Assert.Equal(1, transport.DisposeCalls);
	}

	#endregion

	#region Close

	/// <summary>
	/// Verifies that a session that did nothing wrong is closed with a logout and without an abort.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OnAHealthySession_DoesNotAbortTheTransport()
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport) = await OpenAsync(NewFactory(configure: static script => script.Outputs["hostname"] = ["linux01"]), Options());
		_ = await session.SendCommandAsync("hostname", cancellationToken: Ct);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(0, transport.AbortCalls);
		Assert.Equal(1, transport.DisposeCalls);
		Assert.Equal("exit\n", transport.Inner.Writes[^1]);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a close that does not finish in time is abandoned and the transport is aborted once.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCloseIsAbandoned_AbortsTheTransportOnce()
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport) = await OpenAsync(NewFactory(CloseBehavior.Hang), Options());
		transport.Inner.Close();
		ValueTask dispose = session.DisposeAsync();
		await transport.CloseStarted.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Assert.Equal(0, transport.AbortCalls);

		// Act
		_time.Advance(_closeTimeout);
		await dispose.AsTask().WaitAsync(_realWait, Ct);
		await session.DisposeAsync().AsTask().WaitAsync(_realWait, Ct);

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.Single(_abandoned);

		transport.CompleteClose();
	}

	/// <summary>
	/// Verifies that a session that gave up on an operation and then abandons its close aborts the transport only once.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAFailureAndWhenTheCloseIsAbandoned_AbortsTheTransportOnlyOnce()
	{
		// Arrange
		(DeviceSession session, ControlledCloseTransport transport) = await OpenAsync(NewFactory(CloseBehavior.Hang), Options());
		_ = transport.Inner.On("hang\n", "hang\r\n");
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("hang", cancellationToken: Ct));
		Assert.Equal(1, transport.AbortCalls);
		ValueTask dispose = session.DisposeAsync();
		await transport.CloseStarted.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		_time.Advance(_closeTimeout);
		await dispose.AsTask().WaitAsync(_realWait, Ct);

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.Equal("linux", Assert.Single(_abandoned));

		transport.CompleteClose();
	}

	/// <summary>
	/// Verifies that the close of the transport of an unsupported device type, which no session took over, aborts the transport once when the close is abandoned.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithAnUnsupportedDeviceTypeAndAHangingClose_AbortsTheTransportOnce()
	{
		// Arrange
		ControlledCloseSessionFactory factory = NewFactory(CloseBehavior.Hang);
		Task<DeviceSession> create = factory.ConnectAsync(Options("no_such_device"), Ct);
		ControlledCloseTransport transport = factory.Transports[0];
		await transport.CloseStarted.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Assert.Equal(0, transport.AbortCalls);

		// Act
		_time.Advance(_closeTimeout);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => create.WaitAsync(_realWait, Ct));
		Assert.Equal(1, transport.AbortCalls);

		transport.CompleteClose();
	}

	/// <summary>
	/// Verifies that the close of the transport of an unsupported device type that finishes in time aborts nothing.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithAnUnsupportedDeviceType_DoesNotAbortTheTransport()
	{
		// Arrange
		ControlledCloseSessionFactory factory = NewFactory();

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => factory.ConnectAsync(Options("no_such_device"), Ct));

		// Assert
		ControlledCloseTransport transport = factory.Transports[0];
		Assert.Equal(0, transport.AbortCalls);
		Assert.Equal(1, transport.DisposeCalls);
	}

	#endregion
}
