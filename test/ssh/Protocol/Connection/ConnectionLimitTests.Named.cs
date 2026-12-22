// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.TestKit.Logging;

namespace GoldBull.Ssh.Protocol.Connection;

// Each limit moves with its setting, ends in a refusal or a disconnect, and is named to the peer and in the log without
// anything the peer sent.
// Specification: RFC 4254 sections 4, 5 and 6.4.
public sealed partial class ConnectionLimitTests
{
	// What the peer sends, so that neither the reason nor the log can carry it unnoticed.
	private const string SENT = "payload-of-the-peer";
	private const string HELD = "held@goldbull.test";

	[Theory]
	[InlineData(nameof(SshLimits.MaximumPendingGlobalRequests))]
	[InlineData(nameof(SshLimits.MaximumPendingChannelRequests))]
	[InlineData(nameof(SshLimits.MaximumPendingRequestBytes))]
	[Trait("Case", "TC-LIMITS-016")]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task RequestsBeyondALimit_EndTheConnection_AndNameIt(string limit)
	{
		SshLimits limits = new();

		switch (limit)
		{
			case nameof(SshLimits.MaximumPendingGlobalRequests):
				limits.MaximumPendingGlobalRequests = 2;
				break;
			case nameof(SshLimits.MaximumPendingChannelRequests):
				limits.MaximumPendingChannelRequests = 2;
				break;
			default:
				limits.MaximumPendingRequestBytes = 120;
				break;
		}

		RecordingLogger log = new();
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: Holding(limits), log: log);
		uint number = await peer.OpenFromPeerAsync();
		byte[] data = ConnectionWire.Text(limit == nameof(SshLimits.MaximumPendingRequestBytes) ? SENT + new string('x', 30) : SENT);
		byte[] request = limit == nameof(SshLimits.MaximumPendingChannelRequests)
			? ConnectionWire.Request(number, HELD, wantReply: true, data)
			: ConnectionWire.GlobalRequest(HELD, wantReply: true, data);

		// Two are within every one of the limits; the third goes beyond.
		await peer.SendAsync(request);
		await peer.SendAsync(request);

		// An open is answered although the requests are not, so both have arrived and ended nothing.
		await peer.OpenFromPeerAsync(peerChannel: 8);
		await peer.SendAsync(request);

		string description = await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		Assert.Contains(limit, description, StringComparison.Ordinal);
		Assert.DoesNotContain(SENT, description, StringComparison.Ordinal);
		Assert.Contains(limit, log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(SENT, log.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("window", "channel window")]
	[InlineData("packet", "channel packet size")]
	[Trait("Case", "TC-LIMITS-017")]
	public async Task DataBeyondAChannelsBounds_EndsTheConnection_AndNamesThem(string bound, string name)
	{
		SshLimits limits = bound == "window"
			? new() { DefaultWindowSize = 16 }
			: new() { DefaultMaximumChannelPacketSize = 16 };
		RecordingLogger log = new();
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: Holding(limits), log: log);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.Data(number, System.Text.Encoding.ASCII.GetBytes(SENT)));

		string description = await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		Assert.Contains(name, description, StringComparison.Ordinal);
		Assert.Contains(name, log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(SENT, description + log.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task RepliesBeyondTheQueueLimit_EndTheConnection()
	{
		RecordingLogger log = new();
		await using PeerSession session = new();
		SshServerTransportOptions server = PeerSession.ServerOptions();
		server.Logger = log;
		await using SshTransport transport = await session.ConnectServerAsync(server);
		session.SutEnd.Outgoing.Capacity = 1024;
		await using SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions { Limits = new() { MaximumQueuedReplies = 8 } });
		byte[] request = ConnectionWire.GlobalRequest("flood@goldbull.test", wantReply: true);

		// Far fewer than the default limit, none of whose replies is read.
		for (int sent = 0; sent < 500 && !connection.Closed.IsCompleted; sent++)
		{
			try
			{
				await session.SendAsync(request);
			}
			catch (IOException)
			{
				// The connection has closed its end.
				break;
			}
		}

		await connection.Closed.WaitAsync(TimeSpan.FromSeconds(10), session.Token);
		Assert.Contains(nameof(SshLimits.MaximumQueuedReplies), log.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(nameof(SshLimits.MaximumChannels))]
	[InlineData(nameof(SshLimits.MaximumPendingChannelOpens))]
	[Trait("Case", "TC-LIMITS-015")]
	public async Task OpenBeyondALimit_IsRefused_AndTheLimitIsLogged(string limit)
	{
		bool channels = limit == nameof(SshLimits.MaximumChannels);
		SshLimits limits = channels ? new() { MaximumChannels = 1 } : new() { MaximumPendingChannelOpens = 1 };
		RecordingLogger log = new();
		SshConnectionOptions options = new() { ChannelHandlers = [channels ? new AcceptingChannelHandler() : new SilentChannelHandler()], Limits = limits };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options, log: log);
		await peer.SendAsync(ConnectionWire.Open(SshChannelTypes.SESSION, 1, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));

		if (channels)
		{
			await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION, 1);
		}

		await peer.OpenRefusedAsync(SshChannelOpenFailureReason.ResourceShortage, peerChannel: 2);
		Assert.Contains(limit, log.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task OwnOpenBeyondTheChannelLimit_IsRefused_AndNamesIt()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { Limits = new() { MaximumChannels = 1 } });
		await peer.OpenFromSutAsync();

		SshChannelOpenException refusal = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: peer.Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refusal.FailureReason);
		Assert.Contains(nameof(SshLimits.MaximumChannels), refusal.Message, StringComparison.Ordinal);
		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task EnvironmentVariablesBeyondTheLimit_Fail_AndTheLimitIsLogged()
	{
		RecordingLogger log = new();
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [new AcceptingChannelHandler()],
			ChannelRequestHandlers = [new DelegateChannelRequestHandler(SshSessionRequestNames.ENVIRONMENT)],
			Limits = new() { MaximumChannelEnvironmentVariables = 2 },
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options, log: log);
		uint number = await peer.OpenFromPeerAsync();
		byte[] variable = new PeerDataWriter().WriteString("A").WriteString(SENT).ToArray();
		byte[] request = ConnectionWire.Request(number, SshSessionRequestNames.ENVIRONMENT, wantReply: true, variable);

		foreach (byte reply in new[] { SshMessageNumbers.CHANNEL_SUCCESS, SshMessageNumbers.CHANNEL_SUCCESS, SshMessageNumbers.CHANNEL_FAILURE })
		{
			await peer.SendAsync(request);
			await peer.ExpectAsync(reply, ConnectionPeer.PEER_CHANNEL);
		}

		Assert.Contains(nameof(SshLimits.MaximumChannelEnvironmentVariables), log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(SENT, log.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task OneRequestLargerThanTheByteLimit_IsStillTaken()
	{
		SshConnectionOptions options = new()
		{
			GlobalRequestHandlers = [new DelegateGlobalRequestHandler(HELD)],
			Limits = new() { MaximumPendingRequestBytes = 16 },
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		await peer.SendAsync(ConnectionWire.GlobalRequest(HELD, wantReply: true, new byte[1000]));

		await peer.ExpectAsync(SshMessageNumbers.REQUEST_SUCCESS);
	}

	[Theory]
	[InlineData(nameof(SshLimits.MaximumPendingChannelRequests))]
	[InlineData(nameof(SshLimits.MaximumPendingRequestBytes))]
	[InlineData(nameof(SshLimits.MaximumQueuedReplies))]
	[InlineData(nameof(SshLimits.MaximumChannelEnvironmentVariables))]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task ZeroOrNegativeLimit_IsRefused(string limit)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();

		foreach (int value in new[] { 0, -1 })
		{
			SshLimits limits = new();
			typeof(SshLimits).GetProperty(limit)!.SetValue(limits, value);

			Assert.Throws<ArgumentException>(() => SshConnection.Start(transport, new SshConnectionOptions { Limits = limits }));
		}
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-020")]
	public async Task ConnectionThatReachesALimit_LeavesAnotherAlone()
	{
		SshConnectionOptions options = Holding(new() { MaximumPendingGlobalRequests = 1 });
		await using ConnectionPeer first = await ConnectionPeer.StartAsync(options: options);
		await using ConnectionPeer second = await ConnectionPeer.StartAsync(options: options);
		byte[] request = ConnectionWire.GlobalRequest(HELD, wantReply: true);
		await second.SendAsync(request);

		await first.SendTogetherAsync(request, request);

		await first.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		await second.OpenFromPeerAsync();
	}

	// RFC 4254 section 6.1 takes names from a registry or the form name@domain: neither is longer than 64.
	[Fact]
	[Trait("Case", "TC-CONN-042")]
	public async Task NameLongerThanANameIs_ReachesNoHandler()
	{
		string name = new('n', 65);
		DelegateChannelRequestHandler channel = new(name);
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [new AcceptingChannelHandler(), new AcceptingChannelHandler(name)],
			ChannelRequestHandlers = [channel],
			GlobalRequestHandlers = [new DelegateGlobalRequestHandler(name)],
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		uint number = await peer.OpenFromPeerAsync();

		await peer.SendAsync(ConnectionWire.GlobalRequest(name, wantReply: true));
		await peer.ExpectAsync(SshMessageNumbers.REQUEST_FAILURE);
		await peer.SendAsync(ConnectionWire.Request(number, name, wantReply: true));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_FAILURE, ConnectionPeer.PEER_CHANNEL);
		await peer.OpenRefusedAsync(SshChannelOpenFailureReason.UnknownChannelType, channelType: name, peerChannel: 9);

		Assert.Equal(0, channel.Calls);
	}

	// A close is sent once for a channel and one window adjustment waits at a time, so neither piles up.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-LIMITS-019")]
	public async Task ClosesAndWindowAdjustments_DoNotCountAgainstTheReplyLimit(bool closes)
	{
		AcceptingChannelHandler handler = new(options: new() { WindowSize = 10 });
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(
			options: new() { ChannelHandlers = [handler], Limits = new() { MaximumQueuedReplies = 1 } });
		List<(uint Number, ISshChannel Channel)> channels = await OpenAsync(peer, handler, 3);
		Task stuck = StallSending(peer, channels[0].Channel);

		foreach ((uint number, ISshChannel channel) in channels.Skip(1))
		{
			if (closes)
			{
				await peer.SendAsync(ConnectionWire.Close(number));
				await channel.Closed.WaitAsync(peer.Token);
			}
			else
			{
				await peer.SendAsync(ConnectionWire.Data(number, new byte[10]));
				await channel.Stream.ReadExactlyAsync(new byte[10], peer.Token);
			}
		}

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_DATA, 0u);
		byte expected = closes ? SshMessageNumbers.CHANNEL_CLOSE : SshMessageNumbers.CHANNEL_WINDOW_ADJUST;
		await peer.ExpectAsync(expected, 1u);
		await peer.ExpectAsync(expected, 2u);
		await stuck;
		await peer.ExpectSilenceAsync();
	}

	[Fact]
	[Trait("Case", "TC-CONN-036")]
	public async Task WindowAdjustments_AreAddedUpWhileOneWaitsToBeSent()
	{
		AcceptingChannelHandler handler = new(options: new() { WindowSize = 40 });
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { ChannelHandlers = [handler] });
		List<(uint Number, ISshChannel Channel)> channels = await OpenAsync(peer, handler, 2);
		Task stuck = StallSending(peer, channels[0].Channel);

		// Each half of the window earns an adjustment; only the first can be on its way.
		for (int half = 0; half < 3; half++)
		{
			await peer.SendAsync(ConnectionWire.Data(channels[1].Number, new byte[20]));
			await channels[1].Channel.Stream.ReadExactlyAsync(new byte[20], peer.Token);
		}

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_DATA, 0u);
		Assert.Equal(20u, (await peer.ExpectAsync(SshMessageNumbers.CHANNEL_WINDOW_ADJUST, 1u)).ReadUInt32());
		Assert.Equal(40u, (await peer.ExpectAsync(SshMessageNumbers.CHANNEL_WINDOW_ADJUST, 1u)).ReadUInt32());
		await stuck;
		await peer.ExpectSilenceAsync();
	}

	// The peer's channels are numbered from 0.
	private static async Task<List<(uint Number, ISshChannel Channel)>> OpenAsync(ConnectionPeer peer, AcceptingChannelHandler handler, int count)
	{
		List<(uint, ISshChannel)> channels = [];

		for (uint index = 0; index < count; index++)
		{
			uint number = await peer.OpenFromPeerAsync(peerChannel: index);
			channels.Add((number, await handler.NextAsync(peer.Token)));
		}

		return channels;
	}

	// The writing waits on this data, so that whatever is queued after it stays queued until the peer reads.
	private static Task StallSending(ConnectionPeer peer, ISshChannel channel)
	{
		peer.StopTaking(1024);
		Task stuck = channel.Stream.WriteAsync(new byte[16 * 1024], peer.Token).AsTask();
		Assert.False(stuck.IsCompleted);

		return stuck;
	}

	// Requests under the held name never finish, on a channel or for the connection.
	private static SshConnectionOptions Holding(SshLimits limits) => new()
	{
		ChannelHandlers = [new AcceptingChannelHandler()],
		GlobalRequestHandlers = [new DelegateGlobalRequestHandler(HELD, static _ => new TaskCompletionSource<SshRequestReply>().Task)],
		ChannelRequestHandlers = [new DelegateChannelRequestHandler(HELD, static () => new TaskCompletionSource<bool>().Task)],
		Limits = limits,
	};

	// Answers no open until its connection ends.
	private sealed class SilentChannelHandler : ISshChannelHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			await Task.Delay(Timeout.Infinite, cancellationToken);
	}
}
