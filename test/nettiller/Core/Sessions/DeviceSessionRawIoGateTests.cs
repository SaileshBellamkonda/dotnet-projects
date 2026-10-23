// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the raw calls of a session (<see cref="DeviceSession.WriteAsync"/> and <see cref="DeviceSession.ReadAsync"/>) are operations like the others: one at a time, refused while the session closes,
/// and cancelled by a close that runs out of patience. Used on an idle session they work as they always did.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionRawIoGateTests
{
	private static readonly TimeSpan _closeTimeout = TimeSpan.FromSeconds(4);

	private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(50);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static CommandOptions NoPromptSearch => new() { RefreshPrompt = false };

	private Task<DeviceSession> OpenAsync(GatedTransport transport)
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
			TimeProvider = _time,
			DriverRegistry = DescriptorDriver.RegistryOf(descriptor),
			SessionCloseTimeout = _closeTimeout,
			ReadTimeout = TimeSpan.FromHours(1),
		};
		return DeviceSession.CreateAsync(transport, options, Ct);
	}

	// Moves the fake clock in small steps, with a real pause between them so that the work the session continues with on other threads gets its turn, until the close is over.
	private async Task<TimeSpan> DriveAsync(Task closing)
	{
		TimeSpan before = _time.Elapsed;
		for (int i = 0; i < 600 && !closing.IsCompleted; i++)
		{
			_time.Advance(_step);
			await Task.Delay(1, Ct);
		}

		await closing.WaitAsync(TimeSpan.FromSeconds(5), Ct);
		return _time.Elapsed - before;
	}

	/// <summary>
	/// Verifies that a raw write and a raw read are refused while a command runs, and that the refused write reaches the transport as little as the refused read changes the command.
	/// </summary>
	[Fact]
	public async Task WriteAsync_AndReadAsync_WhileACommandRuns_AreRefused()
	{
		// Arrange
		await using GatedTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport);
		transport.Block();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<CommandResult> running = session.SendCommandAsync("show clock", NoPromptSearch, cancellation.Token);

		// Act
		InvalidOperationException write = await Assert.ThrowsAsync<InvalidOperationException>(() => session.WriteAsync("x\n", Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct));
		InvalidOperationException read = await Assert.ThrowsAsync<InvalidOperationException>(() => session.ReadAsync(Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct));
		await cancellation.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));
		await session.DisposeAsync();

		// Assert
		Assert.Contains("one operation at a time", write.Message, StringComparison.Ordinal);
		Assert.Contains("one operation at a time", read.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("x\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a raw call that is in flight keeps every other call out: another raw write, a raw read, and a command are refused, and the session is usable again when the raw write ended.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WhileARawWriteIsInFlight_RefusesEveryOtherCall()
	{
		// Arrange
		await using GatedTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport);
		transport.HoldWrites();
		Task first = session.WriteAsync("a\n", Ct);

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => session.WriteAsync("b\n", Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct));
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => session.ReadAsync(Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct));
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => session.SendCommandAsync("show clock", NoPromptSearch, Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct));
		transport.ReleaseWrites();
		await first.WaitAsync(TimeSpan.FromSeconds(5), Ct);
		await session.WriteAsync("c\n", Ct);
		await session.DisposeAsync();

		// Assert
		Assert.Contains("a\n", transport.Writes);
		Assert.Contains("c\n", transport.Writes);
		Assert.DoesNotContain("b\n", transport.Writes);
		Assert.DoesNotContain("show clock\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that raw calls on an idle session work, one after the other and between commands, and leave the session ready for the next operation.
	/// </summary>
	[Fact]
	public async Task WriteAsync_AndReadAsync_OnAnIdleSession_Work()
	{
		// Arrange
		await using GatedTransport transport = new(_time, "router>");
		await using DeviceSession session = await OpenAsync(transport);

		// Act
		await session.WriteAsync("x\n", Ct);
		string text = await session.ReadAsync(Ct);
		CommandResult result = await session.SendCommandAsync("show clock", NoPromptSearch, Ct);
		string again = await session.ReadAsync(Ct);

		// Assert
		Assert.Contains("x", text, StringComparison.Ordinal);
		Assert.NotNull(result);
		Assert.NotNull(again);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a raw read fails with the cancellation, and leaves the session ready, when its token is cancelled before it starts.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithACancelledToken_ThrowsAndLeavesTheSessionReady()
	{
		// Arrange
		await using GatedTransport transport = new(_time, "router>");
		await using DeviceSession session = await OpenAsync(transport);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ReadAsync(cancelled.Token));
		CommandResult result = await session.SendCommandAsync("show clock", NoPromptSearch, Ct);

		// Assert
		Assert.NotNull(result);
	}

	/// <summary>
	/// Verifies that raw access still leaves the close without a prompt it can trust: after a raw write the close asks for the prompt before it logs out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterARawWrite_AsksForThePromptBeforeTheLogout()
	{
		// Arrange
		await using GatedTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport);
		int writesAfterOpen = transport.Writes.Count;
		await session.WriteAsync("x", Ct);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["x", "\n", "exit\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a close that starts while a raw write is in flight refuses new calls at once, waits for the write, and logs out after it when it ended in time.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhileARawWriteIsInFlight_WaitsForItAndThenLogsOut()
	{
		// Arrange
		await using GatedTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport);
		int writesAfterOpen = transport.Writes.Count;
		transport.HoldWrites();
		Task raw = session.WriteAsync("a\n", Ct);

		// Act
		Task closing = session.DisposeAsync().AsTask();
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => session.WriteAsync("z\n", Ct));
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => session.ReadAsync(Ct));
		_time.Advance(TimeSpan.FromSeconds(1));

		// DisposeAsync returned its task only once the close waited for the write: a close that did not wait would by now be holding a write of its own.
		bool closedEarly = closing.IsCompleted;
		int writesHeld = transport.HeldWriteCount;
		transport.ReleaseWrites();
		await raw.WaitAsync(TimeSpan.FromSeconds(5), Ct);
		await DriveAsync(closing);

		// Assert
		Assert.False(closedEarly);
		Assert.Equal(1, writesHeld);
		Assert.Equal("a\n", transport.Writes[writesAfterOpen]);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.DoesNotContain("z\n", transport.Writes);
		Assert.True(session.IsShellStateKnown);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a close cancels a raw write that is still in flight when the wait for it runs out, through the token of the session and not the one of the caller, and that the close ends within one close timeout.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenARawWriteStaysInFlight_CancelsItWithinTheCloseTimeout()
	{
		// Arrange
		await using GatedTransport transport = new(_time, "router>");
		DeviceSession session = await OpenAsync(transport);
		int writesAfterOpen = transport.Writes.Count;
		transport.HoldWrites();
		using CancellationTokenSource callerToken = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task raw = session.WriteAsync("a\n", callerToken.Token);

		// Act
		Task closing = session.DisposeAsync().AsTask();
		TimeSpan took = await DriveAsync(closing);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => raw.WaitAsync(TimeSpan.FromSeconds(5), Ct));
		Assert.False(callerToken.IsCancellationRequested);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.False(session.IsShellStateKnown);
		Assert.True(transport.Disposed);
		Assert.True(took <= _closeTimeout);
	}
}
