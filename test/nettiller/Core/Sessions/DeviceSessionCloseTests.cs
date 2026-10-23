// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that <see cref="DeviceSession.DisposeAsync"/> bounds the close of its transport: a close that never returns (a library whose
/// stream and channel disposal wait for each other when the server closes the channel at the same moment) is abandoned after
/// <see cref="DeviceConnectionOptions.SessionCloseTimeout"/> on the fake clock, the transport is aborted once, and closing never throws.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionCloseTests
{
	private static readonly TimeSpan _closeTimeout = TimeSpan.FromSeconds(10);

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

	private ControlledCloseTransport NewTransport(CloseBehavior behavior) => new(new LinuxShellScript().Attach(_time), behavior);

	private static void WaitUntil(Func<bool> condition) =>
		Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(30)), "The condition was not reached.");

	#region DisposeAsync

	/// <summary>
	/// Verifies that a transport close that never returns is abandoned exactly when the close timeout elapses on the fake clock: disposal then returns
	/// normally, logs one warning naming only host, port, and device type, reports the abandonment for the metric, and aborts the transport once.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheTransportCloseNeverReturns_ReturnsAfterTheCloseTimeoutAndWarnsOnce()
	{
		// Arrange
		ControlledCloseTransport transport = NewTransport(CloseBehavior.Hang);
		DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);
		transport.Inner.Close();

		// Act
		ValueTask dispose = session.DisposeAsync();
		await transport.CloseStarted.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Assert.False(dispose.IsCompleted);
		_time.Advance(_closeTimeout - TimeSpan.FromMilliseconds(1));
		Assert.False(dispose.IsCompleted);
		_time.Advance(TimeSpan.FromMilliseconds(1));
		await dispose;

		// Assert
		Assert.False(session.IsAlive);
		CapturedLog warning = Assert.Single(_logger.Entries, static entry => entry.Level == LogLevel.Warning);
		Assert.Contains("device.example.com:2222", warning.Message, StringComparison.Ordinal);
		Assert.Contains("linux", warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, _logger.AllText, StringComparison.Ordinal);
		Assert.Equal("linux", Assert.Single(_abandoned));
		Assert.Equal(1, transport.AbortCalls);

		transport.CompleteClose();
	}

	/// <summary>
	/// Verifies that an abort that throws cannot turn an abandoned close into an exception.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheForceCloseThrows_StillReturnsNormally()
	{
		// Arrange
		ControlledCloseTransport transport = NewTransport(CloseBehavior.Hang);
		transport.AbortThrows = true;
		DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);
		transport.Inner.Close();
		ValueTask dispose = session.DisposeAsync();
		await transport.CloseStarted.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		_time.Advance(_closeTimeout);
		await dispose;

		// Assert
		Assert.Equal(1, transport.AbortCalls);
		Assert.Single(_abandoned);

		transport.CompleteClose();
	}

	/// <summary>
	/// Verifies that disposing an already disposed session whose close was abandoned neither closes again nor warns again.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAnAbandonedClose_IsIdempotent()
	{
		// Arrange
		ControlledCloseTransport transport = NewTransport(CloseBehavior.Hang);
		DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);
		transport.Inner.Close();
		ValueTask first = session.DisposeAsync();
		await transport.CloseStarted.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		_time.Advance(_closeTimeout);
		await first;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(1, transport.DisposeCalls);
		Assert.Equal(1, transport.AbortCalls);
		Assert.Single(_logger.Entries, static entry => entry.Level == LogLevel.Warning);
		Assert.Single(_abandoned);

		transport.CompleteClose();
	}

	/// <summary>
	/// Verifies that a close that was abandoned and then fails when it finally unwinds stays contained: nothing reaches the session, the caller, or the log.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheAbandonedCloseFailsLater_NothingEscapes()
	{
		// Arrange
		ControlledCloseTransport transport = NewTransport(CloseBehavior.Hang);
		DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);
		transport.Inner.Close();
		ValueTask dispose = session.DisposeAsync();
		await transport.CloseStarted.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		_time.Advance(_closeTimeout);
		await dispose;

		// Act
		transport.FailClose(new InvalidOperationException("late failure of the abandoned close"));

		// Assert
		await session.DisposeAsync();
		Assert.Equal(1, transport.DisposeCalls);
		Assert.Single(_logger.Entries, static entry => entry.Level == LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that a transport whose close throws does not make disposal throw, logs no warning, and is not abandoned.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheTransportCloseThrows_DoesNotThrowOrWarn()
	{
		// Arrange
		ControlledCloseTransport transport = NewTransport(CloseBehavior.Throw);
		DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(1, transport.DisposeCalls);
		Assert.True(transport.Inner.Disposed);
		Assert.DoesNotContain(_logger.Entries, static entry => entry.Level >= LogLevel.Warning);
		Assert.Empty(_abandoned);
		Assert.Equal(0, transport.AbortCalls);
	}

	/// <summary>
	/// Verifies that a normal close is unchanged: the transport is closed once, nothing is logged at Warning, and repeating the disposal does nothing.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheTransportClosesNormally_ClosesOnceWithoutWarning()
	{
		// Arrange
		ControlledCloseTransport transport = NewTransport(CloseBehavior.Complete);
		DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);

		// Act
		await session.DisposeAsync();
		await session.DisposeAsync();

		// Assert
		Assert.Equal(1, transport.DisposeCalls);
		Assert.True(transport.Inner.Disposed);
		Assert.False(session.IsAlive);
		Assert.DoesNotContain(_logger.Entries, static entry => entry.Level >= LogLevel.Warning);
		Assert.Empty(_abandoned);
		Assert.Equal(0, transport.AbortCalls);
	}

	#endregion

	#region CreateAsync

	/// <summary>
	/// Verifies that the close of the transport of an unsupported device type is bounded as well: the failure reaches the caller after the close
	/// timeout instead of never.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithAnUnsupportedDeviceTypeAndAHangingClose_FailsAfterTheCloseTimeout()
	{
		// Arrange
		ControlledCloseTransport transport = NewTransport(CloseBehavior.Hang);

		// Act
		Task<DeviceSession> create = DeviceSession.CreateAsync(transport, Options("no_such_device"), Ct);
		await transport.CloseStarted.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		Assert.False(create.IsCompleted);
		_time.Advance(_closeTimeout);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => create);
		Assert.Equal(1, transport.DisposeCalls);
		Assert.Single(_logger.Entries, static entry => entry.Level == LogLevel.Warning);
		Assert.Single(_abandoned);

		transport.CompleteClose();
	}

	#endregion

	#region Defaults

	/// <summary>
	/// Verifies that the close timeout of connection options defaults to 10 seconds.
	/// </summary>
	[Fact]
	public void SessionCloseTimeout_ByDefault_IsTenSeconds()
	{
		// Act
		DeviceConnectionOptions options = new() { Host = "device.example.com", Port = 22, DeviceType = "linux", Transport = TransportDescriptor.ForSshLike() };

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(10), options.SessionCloseTimeout);
		Assert.Null(options.OnSessionCloseAbandoned);
	}

	#endregion
}
