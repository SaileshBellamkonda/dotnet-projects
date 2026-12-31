// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// How an exec channel fails, is cancelled and is closed: while it opens, while it is written to and while its end is awaited.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ExecChannelLifecycleTests
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Open_ThatTheDeviceNeverAnswers_IsAConnectTimeout_AndTheSlotComesBackEveryTime()
	{
		// Arrange
		await using RelayedConnection relayed = await RelayedConnection.OpenAsync(new CarrierServerOptions(), Ct);
		SshConnection connection = relayed.Transport.Connection;
		int before = connection.OpenChannels;
		relayed.Relay.HoldServer();

		// Act: more opens than the budget holds, none of them answered.
		for (int attempt = 0; attempt <= connection.ChannelBudget; attempt++)
		{
			_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(async () =>
				await relayed.Transport.Channels.OpenExecAsync("echo late", new SshChannelOptions { OpenTimeout = TimeSpan.FromMilliseconds(300) }, Ct));
			await RelayedConnection.WaitUntilAsync(() => connection.OpenChannels == before, Ct);
		}

		// Assert: the grants that arrive late are closed by the client, and the connection opens channels again.
		relayed.Relay.Resume();
		await using ISshChannel channel = await relayed.Transport.Channels.OpenExecAsync("hold", cancellationToken: Ct);
		Assert.Equal(before + 1, connection.OpenChannels);
	}

	[Fact]
	public async Task Open_ThatIsCancelled_IsACancellation_AndTheSlotComesBackWithoutAnAnswer()
	{
		// Arrange
		await using RelayedConnection relayed = await RelayedConnection.OpenAsync(new CarrierServerOptions(), Ct);
		SshConnection connection = relayed.Transport.Connection;
		int before = connection.OpenChannels;
		relayed.Relay.HoldServer();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		cancellation.CancelAfter(TimeSpan.FromMilliseconds(300));

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
			await relayed.Transport.Channels.OpenExecAsync("echo late", cancellationToken: cancellation.Token));

		// Assert
		await RelayedConnection.WaitUntilAsync(() => connection.OpenChannels == before, Ct);
		relayed.Relay.Resume();
	}

	[Fact]
	public async Task Open_WhenTheConnectionIsCutMeanwhile_IsAConnectionFailure_AndGivesTheSlotBack()
	{
		// Arrange
		await using RelayedConnection relayed = await RelayedConnection.OpenAsync(new CarrierServerOptions(), Ct);
		SshConnection connection = relayed.Transport.Connection;
		int before = connection.OpenChannels;
		relayed.Relay.HoldServer();
		long sent = relayed.Relay.ClientBytes;
		Task<ISshChannel> open = relayed.Transport.Channels.OpenExecAsync("echo late", cancellationToken: Ct).AsTask();
		await RelayedConnection.WaitUntilAsync(() => relayed.Relay.ClientBytes > sent, Ct);

		// Act
		relayed.Relay.Cut();
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => open.WaitAsync(_bound, Ct));

		// Assert
		await RelayedConnection.WaitUntilAsync(() => connection.OpenChannels == before, Ct);
	}

	[Fact]
	public async Task WaitForExit_ThatIsCancelled_LeavesTheChannelOpen()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await using ISshChannel channel = await transport.Channels.OpenExecAsync("hold", cancellationToken: Ct);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		cancellation.CancelAfter(TimeSpan.FromMilliseconds(200));

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await channel.WaitForExitAsync(cancellation.Token));

		// Assert
		Assert.Equal(SshChannelKind.Exec, channel.Kind);
		Assert.NotNull(channel.ErrorStream);
		Assert.Equal(2, transport.Connection.OpenChannels);
	}

	[Fact]
	public async Task WaitForExit_WhenTheConnectionIsCut_IsAConnectionFailure()
	{
		// Arrange
		await using RelayedConnection relayed = await RelayedConnection.OpenAsync(new CarrierServerOptions(), Ct);
		await using ISshChannel channel = await relayed.Transport.Channels.OpenExecAsync("hold", cancellationToken: Ct);
		Task<SshChannelExit> exit = channel.WaitForExitAsync(Ct).AsTask();

		// Act
		relayed.Relay.Cut();

		// Assert
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => exit.WaitAsync(_bound, Ct));
	}

	[Fact]
	public async Task Write_AfterTheWritingWasCompleted_IsRefused()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await using ISshChannel channel = await transport.Channels.OpenExecAsync("cat", cancellationToken: Ct);
		await channel.CompleteWritingAsync(Ct);

		// Act and Assert
		await channel.CompleteWritingAsync(Ct);
		_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await channel.Stream.WriteAsync((byte[])[1], Ct));
	}

	[Fact]
	public async Task Write_AfterTheChannelWasDisposed_IsAConnectionFailure()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		ISshChannel channel = await transport.Channels.OpenExecAsync("cat", cancellationToken: Ct);
		await channel.DisposeAsync();
		await channel.DisposeAsync();

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await channel.Stream.WriteAsync((byte[])[1], Ct));
		await channel.CompleteWritingAsync(Ct);

		// Assert
		Assert.Equal(1, transport.Connection.OpenChannels);
	}

	[Fact]
	public async Task Write_ThatIsCancelledWhileBlocked_ClosesTheChannel()
	{
		// Arrange
		using SinkDevice sink = new();
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ExecHandler = sink.Handle }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await using ISshChannel channel = await transport.Channels.OpenExecAsync(SinkDevice.COMMAND, cancellationToken: Ct);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		try
		{
			Task blocked = await BlockAWriteAsync(channel, cancellation.Token);

			// Act
			await cancellation.CancelAsync();

			// Assert: the output of a closed channel ends, which the silent device never does on its own.
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => blocked.WaitAsync(_bound, Ct));
			Assert.Equal(0, await channel.Stream.ReadAsync(new byte[1], Ct).AsTask().WaitAsync(_bound, Ct));
		}
		finally
		{
			sink.Open();
		}
	}

	[Fact]
	public async Task CompleteWriting_RefusesTheWritesThatStillWaitForTheirTurn()
	{
		// Arrange
		using SinkDevice sink = new();
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ExecHandler = sink.Handle }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await using ISshChannel channel = await transport.Channels.OpenExecAsync(SinkDevice.COMMAND, cancellationToken: Ct);
		Task blocked;
		Task queued;
		Task done;

		// Act
		try
		{
			blocked = await BlockAWriteAsync(channel, Ct);
			queued = channel.Stream.WriteAsync((byte[])[1], Ct).AsTask();
			done = channel.CompleteWritingAsync(Ct).AsTask();
		}
		finally
		{
			sink.Open();
		}

		// Assert
		await blocked.WaitAsync(_bound, Ct);
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => queued.WaitAsync(_bound, Ct));
		await done.WaitAsync(_bound, Ct);
	}

	[Fact]
	public async Task CompleteWriting_ThatWasCancelled_SendsTheEndOfTheInputWhenItIsCalledAgain()
	{
		// Arrange
		using SinkDevice sink = new();
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ExecHandler = sink.Handle }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await using ISshChannel channel = await transport.Channels.OpenExecAsync(SinkDevice.COMMAND, cancellationToken: Ct);
		Task blocked;
		try
		{
			blocked = await BlockAWriteAsync(channel, Ct);
			using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
			cancellation.CancelAfter(TimeSpan.FromMilliseconds(200));
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await channel.CompleteWritingAsync(cancellation.Token));
		}
		finally
		{
			sink.Open();
		}

		await blocked.WaitAsync(_bound, Ct);

		// Act
		await channel.CompleteWritingAsync(Ct);

		// Assert
		await sink.EndOfInput.WaitAsync(_bound, Ct);
	}

	// Writes until one write stays on the window of the device, which no longer consumes.
	private static async Task<Task> BlockAWriteAsync(ISshChannel channel, CancellationToken cancellationToken)
	{
		byte[] chunk = new byte[256 * 1024];
		for (int i = 0; i < 400; i++)
		{
			Task write = channel.Stream.WriteAsync(chunk, cancellationToken).AsTask();
			if (await Task.WhenAny(write, Task.Delay(TimeSpan.FromMilliseconds(400), Ct)) != write)
			{
				return write;
			}

			await write;
		}

		throw new InvalidOperationException("No write blocked, so the device could not be stalled.");
	}
}
