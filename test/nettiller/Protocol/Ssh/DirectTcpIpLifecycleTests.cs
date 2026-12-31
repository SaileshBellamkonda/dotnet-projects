// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// How a forwarded TCP channel fails, is cancelled and is closed.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class DirectTcpIpLifecycleTests
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Open_ThatRunsOutOfTime_IsAConnectTimeout_AndGivesTheSlotBack()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);

		// Act: a limit under a millisecond has run out when the open starts.
		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(async () =>
			await transport.Channels.OpenDirectTcpIpAsync(CarrierServer.HOST, 9, new SshChannelOptions { OpenTimeout = TimeSpan.FromTicks(1) }, Ct));

		// Assert
		Assert.Equal(1, transport.Connection.OpenChannels);
	}

	[Fact]
	public async Task Open_ThatTheCallerCancelsMeanwhile_IsACancellation_AndGivesTheSlotBack()
	{
		// Arrange
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		CancellingClock clock = new(cancellation);
		await using RelayedConnection relayed = await RelayedConnection.OpenAsync(new CarrierServerOptions(), Ct, clock);
		clock.Armed = true;

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
			await relayed.Transport.Channels.OpenDirectTcpIpAsync(CarrierServer.HOST, 9, cancellationToken: cancellation.Token));

		// Assert
		clock.Armed = false;
		Assert.Equal(1, relayed.Transport.Connection.OpenChannels);
	}

	[Fact]
	public async Task Open_OnAClientThatWasDisconnected_IsAConnectionFailure_AndGivesTheSlotBack()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await transport.Connection.Client.DisconnectAsync(cancellationToken: Ct);
		await Task.Delay(200, Ct);
		Assert.False(transport.Connection.IsClosing);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.Channels.OpenDirectTcpIpAsync(CarrierServer.HOST, 9, cancellationToken: Ct));

		// Assert
		Assert.Equal(1, transport.Connection.OpenChannels);
	}

	[Fact]
	public async Task DataNobodyReads_ClosesTheChannel_AndGivesTheSlotBack()
	{
		// Arrange
		using LoopbackTarget target = new(echo: true);
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => port == target.Port }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await using ISshChannel channel = await transport.Channels.OpenDirectTcpIpAsync(CarrierServer.HOST, target.Port, new SshChannelOptions { MaxBufferedBytes = 1024 }, Ct);

		// Act
		await channel.Stream.WriteAsync(new byte[4096], Ct);

		// Assert
		await RelayedConnection.WaitUntilAsync(() => transport.Connection.OpenChannels == 1, Ct);
		_ = await Assert.ThrowsAnyAsync<Exception>(async () => await channel.Stream.ReadExactlyAsync(new byte[4096], Ct));
	}

	[Fact]
	public async Task AClosedChannel_RefusesWrites_AndCompletingItsWritingDoesNothing()
	{
		// Arrange
		using LoopbackTarget target = new(echo: true);
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => port == target.Port }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		ISshChannel channel = await transport.Channels.OpenDirectTcpIpAsync(CarrierServer.HOST, target.Port, cancellationToken: Ct);
		await channel.DisposeAsync();

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await channel.Stream.WriteAsync((byte[])[1], Ct));
		await channel.CompleteWritingAsync(Ct);
		SshChannelExit exit = await channel.WaitForExitAsync(Ct);

		// Assert
		Assert.Equal(SshChannelKind.DirectTcpIp, channel.Kind);
		Assert.Null(channel.ErrorStream);
		Assert.Null(exit.ExitStatus);
		Assert.Equal(1, transport.Connection.OpenChannels);
	}

	[Fact]
	public async Task Write_AfterTheWritingWasCompleted_IsRefused()
	{
		// Arrange
		using LoopbackTarget target = new(echo: true);
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => port == target.Port }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await using ISshChannel channel = await transport.Channels.OpenDirectTcpIpAsync(CarrierServer.HOST, target.Port, cancellationToken: Ct);
		await channel.CompleteWritingAsync(Ct);
		await channel.CompleteWritingAsync(Ct);

		// Act and Assert
		_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await channel.Stream.WriteAsync((byte[])[1], Ct));
	}

	[Fact]
	public async Task CompleteWriting_ThatWasCancelled_SendsTheEndOfTheInputWhenItIsCalledAgain()
	{
		// Arrange
		using LoopbackTarget target = new(echo: false);
		await using RelayedConnection relayed = await RelayedConnection.OpenAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => port == target.Port }, Ct);
		await using ISshChannel channel = await relayed.Transport.Channels.OpenDirectTcpIpAsync(CarrierServer.HOST, target.Port, cancellationToken: Ct);
		relayed.Relay.HoldClient();
		byte[] chunk = new byte[1024 * 1024];
		Task write = Task.CompletedTask;
		for (int i = 0; i < 400 && write.IsCompleted; i++)
		{
			await write;
			write = channel.Stream.WriteAsync(chunk, Ct).AsTask();
			_ = await Task.WhenAny(write, Task.Delay(TimeSpan.FromMilliseconds(400), Ct));
		}

		Assert.False(write.IsCompleted, "No write blocked, so the relay could not stall the sends.");
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		cancellation.CancelAfter(TimeSpan.FromMilliseconds(200));
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await channel.CompleteWritingAsync(cancellation.Token));
		Task drained = target.WaitForPeersToCloseAsync(Ct);
		relayed.Relay.Resume();
		await write.WaitAsync(_bound, Ct);

		// Act
		await channel.CompleteWritingAsync(Ct);

		// Assert
		await drained.WaitAsync(_bound, Ct);
	}

	[Fact]
	public async Task Write_ThatIsCancelledWhileBlocked_ClosesTheChannel()
	{
		// Arrange
		using LoopbackTarget target = new(echo: false);
		await using RelayedConnection relayed = await RelayedConnection.OpenAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => port == target.Port }, Ct);
		await using ISshChannel channel = await relayed.Transport.Channels.OpenDirectTcpIpAsync(CarrierServer.HOST, target.Port, cancellationToken: Ct);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		relayed.Relay.HoldClient();
		byte[] chunk = new byte[1024 * 1024];
		Task write = Task.CompletedTask;
		for (int i = 0; i < 400 && write.IsCompleted; i++)
		{
			await write;
			write = channel.Stream.WriteAsync(chunk, cancellation.Token).AsTask();
			_ = await Task.WhenAny(write, Task.Delay(TimeSpan.FromMilliseconds(400), Ct));
		}

		Assert.False(write.IsCompleted, "No write blocked, so the relay could not stall the sends.");

		// Act
		await cancellation.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => write.WaitAsync(_bound, Ct));
		Assert.Equal(0, await channel.Stream.ReadAsync(new byte[1], Ct).AsTask().WaitAsync(_bound, Ct));
	}

	// Cancels the caller at the moment the open arms its time limit, which is after the last check of the token before the channel starts.
	private sealed class CancellingClock(CancellationTokenSource caller) : TimeProvider
	{
		internal volatile bool Armed;

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			if (Armed)
			{
				caller.Cancel();
			}

			return System.CreateTimer(callback, state, dueTime, period);
		}
	}
}
