// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The stream contract of a channel, and what a shell or a channel-only transport does when it is cancelled or aborted.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class SshShellAndStreamContractTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous members of the stream are what is under test.")]
	[SuppressMessage("Usage", "VSTHRD103:Call async methods when in an async method", Justification = "The synchronous members of the stream are what is under test.")]
	[SuppressMessage("Performance", "CA1835:Prefer the memory-based overloads", Justification = "The array overload of the stream is what is under test.")]
	public async Task ChannelStream_ReadsAndWritesSynchronously_AndCannotSeek()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await using ISshChannel channel = await transport.Channels.OpenExecAsync("cat", cancellationToken: Ct);
		Stream stream = channel.Stream;
		byte[] first = new byte[2];
		byte[] second = new byte[2];

		// Act
		stream.Write("ab"u8);
		stream.Write((byte[])[(byte)'c', (byte)'d'], 0, 2);
		await stream.WriteAsync((byte[])[(byte)'e'], 0, 1, Ct);
		stream.Flush();
		await stream.FlushAsync(Ct);
		await channel.CompleteWritingAsync(Ct);
		for (int read = 0; read < first.Length;)
		{
			read += stream.Read(first, read, first.Length - read);
		}

		for (int read = 0; read < second.Length;)
		{
			read += stream.Read(second.AsSpan(read));
		}

		int last = await stream.ReadAsync(new byte[1].AsMemory(), Ct);

		// Assert
		Assert.Equal("ab"u8.ToArray(), first);
		Assert.Equal("cd"u8.ToArray(), second);
		Assert.Equal(1, last);
		Assert.True(stream.CanRead);
		Assert.True(stream.CanWrite);
		Assert.False(stream.CanSeek);
		_ = Assert.Throws<NotSupportedException>(() => stream.Length);
		_ = Assert.Throws<NotSupportedException>(() => stream.Position);
		_ = Assert.Throws<NotSupportedException>(() => stream.Position = 0);
		_ = Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
		_ = Assert.Throws<NotSupportedException>(() => stream.SetLength(0));
		Assert.False(channel.ErrorStream!.CanWrite);
		_ = await Assert.ThrowsAsync<NotSupportedException>(async () => await channel.ErrorStream.WriteAsync((byte[])[1], Ct));
	}

	[Fact]
	public async Task ShellWrite_ThatIsCancelledWhileBlocked_EndsTheShell()
	{
		// Arrange
		await using RelayedConnection relayed = await RelayedConnection.OpenAsync(new CarrierServerOptions(), Ct);
		SshShellTransport transport = relayed.Transport;
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		relayed.Relay.HoldClient();
		string block = new('x', 1024 * 1024);
		Task write = Task.CompletedTask;
		for (int i = 0; i < 400 && write.IsCompleted; i++)
		{
			await write;
			write = transport.WriteAsync(block, cancellation.Token).AsTask();
			_ = await Task.WhenAny(write, Task.Delay(TimeSpan.FromMilliseconds(400), Ct));
		}

		Assert.False(write.IsCompleted, "No write blocked, so the relay could not stall the sends.");

		// Act
		await cancellation.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => write.WaitAsync(TimeSpan.FromSeconds(30), Ct));
		Assert.False(transport.IsAlive);
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync("late", Ct));
	}

	[Fact]
	public async Task ChannelOnlyTransport_ReportsItsConnection_AndAbortEndsIt()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport shell = await SshHarness.ConnectAsync(server, Ct);
		DeviceTransportRequest request = SshHarness.Request(server);
		SshConnection connection = await SshConnection.OpenAsync(request, SshHarness.Pinned(server), SshHarness.Stack, Ct);
		await using SshChannelOnlyTransport transport = SshChannelOnlyTransport.Start(connection);
		DeviceConnectionDetails details = ((IDeviceConnectionDetailsSource)transport).ConnectionDetails;

		// Act
		transport.Abort();

		// Assert
		Assert.Equal(((IDeviceConnectionDetailsSource)shell).ConnectionDetails.GetType(), details.GetType());
		Assert.False(transport.IsAlive);
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.Channels.OpenExecAsync("echo late", cancellationToken: Ct));
	}

	[Fact]
	public async Task Connect_WhenTheConnectionIdentityHookThrows_Fails_AndLeavesNoSession()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		SshOptions options = SshHarness.Pinned(server);
		options.ConfigureConnectionIdentity = static _ => throw new InvalidOperationException("callback");

		// Act
		Exception? failure = await Record.ExceptionAsync(async () => await SshHarness.Factory(options).CreateAsync(SshHarness.Request(server), Ct));

		// Assert
		Assert.NotNull(failure);
		Assert.Equal(0, server.AcceptedConnections);
	}
}
