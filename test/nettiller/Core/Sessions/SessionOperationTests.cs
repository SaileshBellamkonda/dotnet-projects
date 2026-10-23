// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how a session runs operations: one at a time, cancellation, the shell state after a failure, secret scrubbing, and the bounded close.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionOperationTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static Task<DeviceSession> OpenAsync(GatedTransport transport, ManualTimeProvider time, TimeSpan? closeTimeout = null)
	{
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos();
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = descriptor.Name,
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = time,
			DriverRegistry = DescriptorDriver.RegistryOf(descriptor),
			SessionCloseTimeout = closeTimeout ?? TimeSpan.FromSeconds(10),
		};
		return DeviceSession.CreateAsync(transport, options, Token);
	}

	/// <summary>
	/// Verifies that a second operation that starts while one is in flight is refused, and that the first one still completes.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhileAnotherOperationRuns_IsRefused()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using GatedTransport transport = new(time, "router>");
		await using DeviceSession session = await OpenAsync(transport, time);
		transport.HoldWrites();
		Task<CommandResult> first = session.SendCommandAsync("show clock", new CommandOptions { RefreshPrompt = false }, Token);

		// Act
		InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => session.SendCommandAsync("show version", cancellationToken: Token));
		transport.ReleaseWrites();
		CommandResult result = await first.WaitAsync(TimeSpan.FromSeconds(5), Token);

		// Assert
		Assert.Contains("one operation at a time", error.Message, StringComparison.Ordinal);
		Assert.Single(transport.Writes, static write => write == "show clock\n");
		Assert.DoesNotContain("show version\n", transport.Writes);
		Assert.NotNull(result);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that cancelling a read in flight ends the operation at once with the cancellation, poisons the session, and leaves the logout unsent.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenCancelledMidRead_EndsAtOnceAndPoisonsTheSession()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using GatedTransport transport = new(time, "router>");
		DeviceSession session = await OpenAsync(transport, time);
		transport.HoldWrites();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<CommandResult> running = session.SendCommandAsync("show clock", new CommandOptions { RefreshPrompt = false }, cancellation.Token);
		await cancellation.CancelAsync();

		// Act
		OperationCanceledException error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(1), Token));
		int writes = transport.Writes.Count;
		await session.DisposeAsync();

		// Assert
		Assert.NotNull(error);
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(writes, transport.Writes.Count);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that cancelling while the session waits for the reply of a command ends the operation within a second of real time, poisons the session, and sends no logout.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenCancelledWhileWaitingForTheReply_EndsWithinASecond()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using GatedTransport transport = new(time, "router>");
		DeviceSession session = await OpenAsync(transport, time);
		transport.Block();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<CommandResult> running = session.SendCommandAsync("show clock", new CommandOptions { RefreshPrompt = false }, cancellation.Token);
		await cancellation.CancelAsync();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(1), Token));
		transport.Release();
		int writes = transport.Writes.Count;
		await session.DisposeAsync();

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(writes, transport.Writes.Count);
		Assert.Contains("show clock\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a read that times out poisons the session, because the shell may still be printing.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheReadTimesOut_PoisonsTheSession()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		device.Transport.On("hang\n", "hang\r\n");
		DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("hang", new CommandOptions { RefreshPrompt = false }, Token));
		int writes = device.Transport.Writes.Count;
		await session.DisposeAsync();

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(writes, device.Transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the output a timeout carries has the login password and the enable secret masked.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheReadTimesOut_MasksTheSecretsInThePartialOutput()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		device.Transport.On("dump\n", "dump\r\nuser pass " + TestSessions.PASSWORD + " enable " + TestSessions.SECRET + "\r\n");
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);

		// Act
		DeviceReadTimeoutException error = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("dump", new CommandOptions { RefreshPrompt = false }, Token));

		// Assert
		Assert.Contains("user pass", error.PartialOutput, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, error.PartialOutput, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.SECRET, error.PartialOutput, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, error.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure the session judged from a complete reply (an argument it refused) is not turned into a poison by a caller that reports every failure it sees.
	/// </summary>
	[Fact]
	public async Task NoteOperationFailure_WithAFailureTheSessionJudgedSafe_KeepsTheShellStateKnown()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time, PlatformMode.Enable);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		ArgumentException refused = await Assert.ThrowsAsync<ArgumentException>(() => session.SendConfigAsync(["a\nb"], cancellationToken: Token));

		// Act
		session.NoteOperationFailure(refused);

		// Assert
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a failure the session did not judge is a poison, and that reporting it again changes nothing.
	/// </summary>
	[Fact]
	public async Task NoteOperationFailure_WithAnUnknownFailure_PoisonsTheSession()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);

		// Act
		session.NoteOperationFailure(new IOException("lost"));
		session.NoteOperationFailure(new IOException("lost again"));

		// Assert
		Assert.False(session.IsShellStateKnown);
		_ = Assert.Throws<ArgumentNullException>(() => session.NoteOperationFailure(null!));
	}

	/// <summary>
	/// Verifies that the log of a failed operation names the type of the exception and nothing it says, because a message can carry device text or a secret.
	/// </summary>
	[Fact]
	public async Task NoteOperationFailure_LogsTheTypeOfTheFailureOnly()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		CapturingLogger logger = new();
		DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time, logger);

		// Act
		session.NoteOperationFailure(new IOException("the device said " + TestSessions.PASSWORD));
		await session.DisposeAsync();

		// Assert
		Assert.Contains("IOException", logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("the device said", logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the wait for the echo of a command is the read timeout or ten seconds, whichever is shorter: a device that never echoes is reported at that moment.
	/// </summary>
	[Theory]
	[InlineData(3, 3)]
	[InlineData(60, 10)]
	public async Task SendCommandAsync_WhenTheEchoNeverArrives_FailsAtTheShorterOfTheReadTimeoutAndTenSeconds(int readTimeoutSeconds, int expectedSeconds)
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		device.Transport.On("silent\n", string.Empty);
		PlatformDescriptor descriptor = VendorDescriptors.CiscoIos();
		DeviceConnectionOptions options = TestSessions.Options(descriptor.Name, time, readTimeout: TimeSpan.FromSeconds(readTimeoutSeconds), driverRegistry: DescriptorDriver.RegistryOf(descriptor));
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, options);
		TimeSpan before = time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("silent", new CommandOptions { RefreshPrompt = false }, Token));

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), time.Elapsed - before);
	}

	/// <summary>
	/// Verifies that a session cannot be used after it is closed.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AfterDispose_ThrowsObjectDisposed()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		await session.DisposeAsync();

		// Act
		// Assert
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => session.SendCommandAsync("show clock", cancellationToken: Token));
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => session.SendConfigAsync(["hostname x"], cancellationToken: Token));
	}

	/// <summary>
	/// Verifies that the graceful logout is bounded by the close timeout: a device that stops answering cannot hold the close for the length of a read timeout. The session sat idle for a
	/// quiet window, so the close asks for the prompt first and waits for the device.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheDeviceStopsAnswering_EndsWithinTheCloseTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using GatedTransport transport = new(time, "router>");
		DeviceSession session = await OpenAsync(transport, time, TimeSpan.FromSeconds(3));
		time.Advance(VendorDescriptors.CiscoIos().Timing.ModeCheckSettle);
		transport.Block();

		// Act
		Task closing = session.DisposeAsync().AsTask();
		bool finishedEarly = closing.IsCompleted;
		await time.AdvanceUntilCompletedAsync(closing, TimeSpan.FromSeconds(1));
		await closing.WaitAsync(TimeSpan.FromSeconds(5), Token);

		// Assert
		Assert.False(finishedEarly);
		Assert.True(transport.Disposed);
		Assert.True(time.Elapsed >= TimeSpan.FromSeconds(3));
		Assert.True(time.Elapsed < TimeSpan.FromSeconds(10));
	}

	/// <summary>
	/// Verifies that a transport that is gone when the session closes is simply disposed, with no write attempted.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheDeviceClosedTheChannel_WritesNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);
		DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, time);
		int before = device.Transport.Writes.Count;
		device.Transport.Close();

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(before, device.Transport.Writes.Count);
		Assert.True(device.Transport.Disposed);
		Assert.False(session.IsAlive);
	}

	/// <summary>
	/// Verifies that a device type with no driver fails the open and still closes the transport.
	/// </summary>
	[Fact]
	public async Task CreateAsync_WithAnUnknownDeviceType_ClosesTheTransport()
	{
		// Arrange
		ManualTimeProvider time = new();
		ModalDevice device = new(time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => TestSessions.OpenAsync("no_such_platform", device.Transport, time));

		// Assert
		Assert.True(device.Transport.Disposed);
	}
}
