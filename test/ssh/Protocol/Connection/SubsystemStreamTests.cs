// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// A subsystem over a session channel, and what its stream promises: where it ends, what a call that cannot complete
/// throws, and that both directions run at once. The expectations are those <c>ISshDuplex.Stream</c> states.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.3 and 6.5.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SubsystemStreamTests
{
	private const string NAME = "echo@goldbull.test";

	// How a call that cannot complete is brought to an end.
	private const string CANCEL = "the caller cancels";
	private const string DISPOSE = "this side disposes the stream";
	private const string DISCONNECT = "the peer disconnects";
	private const string LOST_CARRIER = "the carrier is lost without a word";

	// Less than the peer's own limit, so that a call that hangs fails as a timeout and cannot pass for a cancelled one.
	private static readonly TimeSpan s_hang = TimeSpan.FromSeconds(10);

	[Fact]
	[Trait("Case", "TC-SESSREQ-001")]
	public async Task Subsystem_GetsAByteStreamInBothDirections()
	{
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], Subsystems = [new EchoSubsystem(NAME)] };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SUBSYSTEM, wantReply: true, ConnectionWire.Text(NAME)));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
		await peer.SendAsync(ConnectionWire.Data(number, "ping"u8));

		PeerDataReader data = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_DATA, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal("ping", Encoding.UTF8.GetString(data.ReadString().Span));
	}

	[Fact]
	[Trait("Case", "TC-SESSREQ-002")]
	public async Task UnknownSubsystem_Fails()
	{
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], Subsystems = [new EchoSubsystem(NAME)] };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SUBSYSTEM, wantReply: true, ConnectionWire.Text("made-up@example.com")));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
	}

	// The side that asks for a subsystem reads and writes the same stream as the side that serves it.
	[Fact]
	[Trait("Case", "TC-SESSREQ-001")]
	public async Task Client_AsksForASubsystem_AndUsesItsStream()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(sutIsServer: false);
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync();

		Task<bool> asked = channel.SendRequestAsync(SshSessionRequests.Subsystem(NAME), peer.Token).AsTask();
		PeerDataReader request = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_REQUEST, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal(SshSessionRequestNames.SUBSYSTEM, request.ReadText());
		await peer.SendAsync(ConnectionWire.ChannelSuccess(number));
		Assert.True(await asked);
		await channel.Stream.WriteAsync("ping"u8.ToArray(), peer.Token);

		PeerDataReader sent = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_DATA, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal("ping", sent.ReadText());
		await peer.SendTogetherAsync(ConnectionWire.Data(number, "pong"u8), ConnectionWire.Eof(number), ConnectionWire.Close(number));
		byte[] answer = new byte[4];
		await channel.Stream.ReadExactlyAsync(answer, peer.Token);
		Assert.Equal("pong"u8.ToArray(), answer);
		Assert.Equal(0, await channel.Stream.ReadAsync(answer, peer.Token));
	}

	[Fact]
	[Trait("Case", "TC-CONN-021")]
	public async Task EndOfFile_EndsOneDirectionAtATime()
	{
		HeldSubsystem subsystem = new(NAME);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: Serving(subsystem));
		(ISshChannel channel, uint number) = await StartSubsystemAsync(peer, subsystem);

		await peer.SendTogetherAsync(ConnectionWire.Data(number, "ab"u8), ConnectionWire.Eof(number));
		byte[] received = new byte[2];
		await channel.Stream.ReadExactlyAsync(received, peer.Token);

		Assert.Equal("ab"u8.ToArray(), received);
		Assert.Equal(0, await channel.Stream.ReadAsync(received, peer.Token));
		Assert.Equal(0, await channel.Stream.ReadAsync(received, peer.Token));
		await channel.Stream.WriteAsync("x"u8.ToArray(), peer.Token);
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_DATA, ConnectionPeer.PEER_CHANNEL);
		await channel.CompleteWritesAsync(peer.Token);
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_EOF, ConnectionPeer.PEER_CHANNEL);
		await peer.ExpectSilenceAsync();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-CONN-022")]
	public async Task DisposingTheStreamAndTheChannel_ClosesOnce(bool streamFirst)
	{
		HeldSubsystem subsystem = new(NAME);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: Serving(subsystem));
		(ISshChannel channel, uint number) = await StartSubsystemAsync(peer, subsystem);
		Stream stream = channel.Stream;
		Stream errors = channel.GetExtendedDataStream(1);

		if (streamFirst)
		{
			await stream.DisposeAsync();
			await channel.DisposeAsync();
		}
		else
		{
			await channel.DisposeAsync();
			await stream.DisposeAsync();
		}

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
		await peer.ExpectSilenceAsync();
		await peer.SendAsync(ConnectionWire.Close(number));
		await peer.ExpectSilenceAsync();
		Assert.False(stream.CanRead);
		Assert.False(stream.CanWrite);
		Assert.False(errors.CanRead);
		Assert.False(errors.CanWrite);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => stream.ReadAsync(new byte[1], peer.Token).AsTask());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => stream.WriteAsync(new byte[1], peer.Token).AsTask());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => errors.ReadAsync(new byte[1], peer.Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CONN-008")]
	public async Task CancelledRead_Throws_AndLosesNothing()
	{
		HeldSubsystem subsystem = new(NAME);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: Serving(subsystem));
		(ISshChannel channel, uint number) = await StartSubsystemAsync(peer, subsystem);
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(peer.Token);
		byte[] received = new byte[4];

		Task<int> pending = channel.Stream.ReadAsync(received, abandon.Token).AsTask();
		await peer.ExpectSilenceAsync();
		Assert.False(pending.IsCompleted);
		await abandon.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(s_hang, peer.Token));
		await peer.SendAsync(ConnectionWire.Data(number, "kept"u8));
		await peer.ExpectSilenceAsync();

		// A token that is cancelled already takes nothing either.
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => channel.Stream.ReadAsync(received, abandon.Token).AsTask());
		await channel.Stream.ReadExactlyAsync(received, peer.Token);
		Assert.Equal("kept"u8.ToArray(), received);
	}

	[Theory]
	[InlineData(CANCEL, typeof(OperationCanceledException))]
	[InlineData(DISPOSE, typeof(ObjectDisposedException))]
	[InlineData(DISCONNECT, typeof(SshDisconnectedException))]
	[InlineData(LOST_CARRIER, typeof(SshDisconnectedException))]
	[Trait("Case", "TC-CONN-037")]
	public async Task PendingAndLaterCalls_ThrowWhatEndedThem(string ending, Type expected)
	{
		HeldSubsystem subsystem = new(NAME);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: Serving(subsystem));
		(ISshChannel channel, _) = await StartSubsystemAsync(peer, subsystem, window: 0);
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(peer.Token);
		Task read = channel.Stream.ReadAsync(new byte[1], abandon.Token).AsTask();
		Task write = channel.Stream.WriteAsync(new byte[1], abandon.Token).AsTask();
		await peer.ExpectSilenceAsync();
		Assert.False(read.IsCompleted);
		Assert.False(write.IsCompleted);

		switch (ending)
		{
			case CANCEL:
				await abandon.CancelAsync();
				break;
			case DISPOSE:
				await channel.Stream.DisposeAsync();
				break;
			case DISCONNECT:
				await peer.SendAsync(ConnectionWire.Disconnect());
				break;
			default:
				await peer.DropAsync();
				break;
		}

		Assert.IsType(expected, await Record.ExceptionAsync(() => read.WaitAsync(s_hang, peer.Token)), exactMatch: false);
		Assert.IsType(expected, await Record.ExceptionAsync(() => write.WaitAsync(s_hang, peer.Token)), exactMatch: false);

		if (ending != CANCEL)
		{
			Assert.IsType(expected, await Record.ExceptionAsync(() => channel.Stream.ReadAsync(new byte[1], peer.Token).AsTask()), exactMatch: false);
			Assert.IsType(expected, await Record.ExceptionAsync(() => channel.Stream.WriteAsync(new byte[1], peer.Token).AsTask()), exactMatch: false);
		}
	}

	// A channel handler returns once its connection is gone. That must not pass for this side having disposed the channel.
	[Fact]
	[Trait("Case", "TC-CONN-037")]
	public async Task HandlerThatReturnsOnALostConnection_DoesNotHideTheLoss()
	{
		AcceptingChannelHandler handler = new();
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [handler] });
		uint number = await peer.OpenFromPeerAsync();
		ISshChannel channel = await handler.NextAsync(peer.Token);

		await peer.SendTogetherAsync(ConnectionWire.Data(number, "left"u8), ConnectionWire.Disconnect());
		await channel.Closed.WaitAsync(peer.Token);

		// Nothing tells when the handler has returned; too short a wait only lets a fault pass.
		await Task.Delay(TimeSpan.FromMilliseconds(200), peer.Token);

		byte[] received = new byte[4];
		await channel.Stream.ReadExactlyAsync(received, peer.Token);
		Assert.Equal("left"u8.ToArray(), received);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => channel.Stream.ReadAsync(received, peer.Token).AsTask());
		await Assert.ThrowsAsync<SshDisconnectedException>(() => channel.Stream.WriteAsync(received, peer.Token).AsTask());
	}

	// Both directions far larger than either window, so that each only goes on while the other is served.
	[Fact]
	[Trait("Case", "TC-SESSREQ-001")]
	public async Task LargeTransfers_RunInBothDirectionsAtOnce()
	{
		const int LENGTH = 4 * 1024 * 1024;
		const int CHUNK = 32 * 1024;
		const uint PEER_WINDOW = 64 * 1024;
		byte[] outgoing = [.. Enumerable.Range(0, LENGTH).Select(static index => (byte)(index % 251))];
		byte[] incoming = [.. Enumerable.Range(0, LENGTH).Select(static index => (byte)(index % 241))];
		HeldSubsystem subsystem = new(NAME);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: Serving(subsystem));
		await peer.SendAsync(ConnectionWire.Open(SshChannelTypes.SESSION, ConnectionPeer.PEER_CHANNEL, PEER_WINDOW, ConnectionPeer.PACKET));
		PeerDataReader confirmation = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION, ConnectionPeer.PEER_CHANNEL);
		uint number = confirmation.ReadUInt32();
		long allowed = confirmation.ReadUInt32();
		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SUBSYSTEM, wantReply: true, ConnectionWire.Text(NAME)));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);
		ISshChannel channel = await subsystem.Channel.WaitAsync(peer.Token);

		byte[] read = new byte[LENGTH];
		Task reading = channel.Stream.ReadExactlyAsync(read, peer.Token).AsTask();
		Task writing = channel.Stream.WriteAsync(outgoing, peer.Token).AsTask();
		byte[] arrived = new byte[LENGTH];
		int sent = 0;
		int received = 0;

		while (sent < LENGTH || received < LENGTH)
		{
			for (; sent < LENGTH && allowed >= CHUNK; sent += CHUNK, allowed -= CHUNK)
			{
				await peer.SendAsync(ConnectionWire.Data(number, incoming.AsSpan(sent, CHUNK)));
			}

			PeerDataReader message = new(await peer.ReadAsync());
			byte type = message.ReadByte();
			Assert.True(type is SshMessageNumbers.CHANNEL_DATA or SshMessageNumbers.CHANNEL_WINDOW_ADJUST, $"Message {type}.");
			Assert.Equal(ConnectionPeer.PEER_CHANNEL, message.ReadUInt32());

			if (type == SshMessageNumbers.CHANNEL_WINDOW_ADJUST)
			{
				allowed += message.ReadUInt32();
				continue;
			}

			ReadOnlyMemory<byte> data = message.ReadString();
			data.CopyTo(arrived.AsMemory(received));
			received += data.Length;
			await peer.SendAsync(ConnectionWire.WindowAdjust(number, (uint)data.Length));
		}

		await reading;
		await writing;
		Assert.Equal(incoming, read);
		Assert.Equal(outgoing, arrived);
	}

	private static SshConnectionOptions Serving(ISshSubsystem subsystem) =>
		new() { ChannelHandlers = [new AcceptingChannelHandler()], Subsystems = [subsystem] };

	private static async Task<(ISshChannel Channel, uint Number)> StartSubsystemAsync(ConnectionPeer peer, HeldSubsystem subsystem, uint window = ConnectionPeer.WINDOW)
	{
		uint number = await peer.OpenFromPeerAsync(window);
		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SUBSYSTEM, wantReply: true, ConnectionWire.Text(NAME)));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_SUCCESS, ConnectionPeer.PEER_CHANNEL);

		return (await subsystem.Channel.WaitAsync(peer.Token), number);
	}

	// Accepts and leaves the channel to the test, until the channel or the connection ends.
	private sealed class HeldSubsystem(string name) : ISshSubsystem
	{
		private readonly TaskCompletionSource<ISshChannel> _channel = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string Name => name;

		public Task<ISshChannel> Channel => _channel.Task;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			_channel.SetResult(await request.AcceptAsync(cancellationToken));
			await Task.Delay(Timeout.Infinite, cancellationToken);
		}
	}
}
