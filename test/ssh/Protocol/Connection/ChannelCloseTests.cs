// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>End of file, close and messages for channels that cannot take them (RFC 4254 sections 5.3 and 5.4).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class ChannelCloseTests
{
	[Fact]
	[Trait("Case", "TC-CONN-021")]
	public async Task CompletingWrites_SendsEofOnce_AndKeepsReading()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync();

		await channel.CompleteWritesAsync(peer.Token);
		await channel.CompleteWritesAsync(peer.Token);
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_EOF, ConnectionPeer.PEER_CHANNEL);
		await peer.ExpectSilenceAsync();
		await peer.SendAsync(ConnectionWire.Data(number, "x"u8));

		byte[] received = new byte[1];
		await channel.Stream.ReadExactlyAsync(received, peer.Token);
		Assert.Equal("x", Encoding.UTF8.GetString(received));
	}

	[Fact]
	[Trait("Case", "TC-CONN-022")]
	public async Task CloseFromThePeer_IsAnsweredOnce_AndFreesTheChannel()
	{
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], Limits = new() { MaximumChannels = 1 } };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Close(number));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
		await peer.ExpectSilenceAsync();
		await peer.OpenFromPeerAsync(peerChannel: 8);
	}

	[Fact]
	[Trait("Case", "TC-CONN-023")]
	public async Task CrossingCloses_ReleaseTheChannelOnce()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync();

		Task close = channel.DisposeAsync().AsTask();
		await peer.SendAsync(ConnectionWire.Close(number));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
		await close;
		await channel.Closed.WaitAsync(peer.Token);
		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-CONN-024")]
	public async Task Close_DoesNotWaitForWindow()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 0);
		Task write = channel.Stream.WriteAsync("x"u8.ToArray(), peer.Token).AsTask();

		Task close = channel.DisposeAsync().AsTask();

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => write.WaitAsync(peer.Token));
		await peer.SendAsync(ConnectionWire.Close(number));
		await close.WaitAsync(peer.Token);
	}

	[Fact]
	[Trait("Case", "TC-CONN-025")]
	public async Task DataBeforeClose_IsDelivered()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync();

		await peer.SendTogetherAsync(ConnectionWire.Data(number, "last words"u8), ConnectionWire.Close(number));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);

		using MemoryStream received = new();
		await channel.Stream.CopyToAsync(received, peer.Token);
		Assert.Equal("last words", Encoding.UTF8.GetString(received.ToArray()));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CONN-026")]
	public async Task DataAfterEof_Disconnects(bool extended)
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(_, uint number) = await peer.OpenFromSutAsync();

		await peer.SendAsync(ConnectionWire.Eof(number));
		await peer.SendAsync(extended ? ConnectionWire.ExtendedData(number, SshExtendedDataTypes.STANDARD_ERROR, "x"u8) : ConnectionWire.Data(number, "x"u8));

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-CONN-027")]
	public async Task DataAfterClose_Disconnects()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(_, uint number) = await peer.OpenFromSutAsync();

		await peer.SendAsync(ConnectionWire.Close(number));
		await peer.SendAsync(ConnectionWire.Data(number, "x"u8));

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Theory]
	[InlineData(SshMessageNumbers.CHANNEL_DATA)]
	[InlineData(SshMessageNumbers.CHANNEL_EOF)]
	[InlineData(SshMessageNumbers.CHANNEL_CLOSE)]
	[InlineData(SshMessageNumbers.CHANNEL_REQUEST)]
	[InlineData(SshMessageNumbers.CHANNEL_WINDOW_ADJUST)]
	[Trait("Case", "TC-CONN-028")]
	public async Task MessageForAnUnknownChannel_Disconnects(byte message)
	{
		const uint UNKNOWN = 77;
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();

		await peer.SendAsync(message switch
		{
			SshMessageNumbers.CHANNEL_DATA => ConnectionWire.Data(UNKNOWN, "x"u8),
			SshMessageNumbers.CHANNEL_EOF => ConnectionWire.Eof(UNKNOWN),
			SshMessageNumbers.CHANNEL_CLOSE => ConnectionWire.Close(UNKNOWN),
			SshMessageNumbers.CHANNEL_REQUEST => ConnectionWire.Request(UNKNOWN, SshSessionRequestNames.SHELL, wantReply: true),
			_ => ConnectionWire.WindowAdjust(UNKNOWN, 1),
		});

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-CONN-037")]
	public async Task Disconnect_EndsEveryPendingCall()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, _) = await peer.OpenFromSutAsync(window: 0);
		Task write = channel.Stream.WriteAsync("x"u8.ToArray(), peer.Token).AsTask();
		Task read = channel.Stream.ReadExactlyAsync(new byte[1], peer.Token).AsTask();
		Task channelRequest = channel.SendRequestAsync(new SshRequest(SshSessionRequestNames.SHELL, default, WantReply: true), peer.Token).AsTask();
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_REQUEST, ConnectionPeer.PEER_CHANNEL);
		Task globalRequest = peer.Connection.SendGlobalRequestAsync(new SshRequest("ping@goldbull.test", default, WantReply: true), peer.Token).AsTask();
		await peer.ExpectAsync(SshMessageNumbers.GLOBAL_REQUEST);
		Task open = peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: peer.Token).AsTask();
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN);

		await peer.SendAsync(new PeerDataWriter()
			.WriteByte(SshMessageNumbers.DISCONNECT)
			.WriteUInt32((uint)SshDisconnectReason.ByApplication)
			.WriteString("bye")
			.WriteString(string.Empty)
			.ToArray());

		foreach (Task pending in (Task[])[write, read, channelRequest, globalRequest, open])
		{
			await Assert.ThrowsAnyAsync<SshException>(() => pending);
		}

		await peer.Connection.Closed.WaitAsync(peer.Token);
		await channel.Closed.WaitAsync(peer.Token);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SESSREQ-013")]
	public async Task RequestOnAClosingChannel_GetsNothing(bool wantReply)
	{
		DelegateChannelRequestHandler handler = new(SshSessionRequestNames.SIGNAL);
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelRequestHandlers = [handler] });
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync();
		Task close = channel.DisposeAsync().AsTask();
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);

		await peer.SendAsync(ConnectionWire.Request(number, SshSessionRequestNames.SIGNAL, wantReply, ConnectionWire.Text(SshSignalNames.TERMINATE)));

		await peer.ExpectSilenceAsync();
		await peer.SendAsync(ConnectionWire.Close(number));
		await close;
		await peer.ExpectSilenceAsync();
	}
}
