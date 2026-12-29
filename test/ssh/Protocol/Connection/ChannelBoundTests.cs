// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>What bounds the channels: windows out of one budget, places, pending opens and unsent replies.</summary>
/// <remarks>Specification: RFC 4254 sections 5.1 and 5.2.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ChannelBoundTests
{
	[Fact]
	[Trait("Case", "TC-CONN-035")]
	public async Task Window_IsGivenBackOnlyAsDataIsRead()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(options: new() { WindowSize = 100 });

		await peer.SendAsync(ConnectionWire.Data(number, new byte[100]));
		await peer.ExpectSilenceAsync();
		await channel.Stream.ReadExactlyAsync(new byte[100], peer.Token);

		Assert.Equal(100u, (await peer.ExpectAsync(SshMessageNumbers.CHANNEL_WINDOW_ADJUST, ConnectionPeer.PEER_CHANNEL)).ReadUInt32());
		await peer.SendAsync(ConnectionWire.Data(number, new byte[100]));
		await channel.Stream.ReadExactlyAsync(new byte[100], peer.Token);
	}

	[Fact]
	[Trait("Case", "TC-CONN-035")]
	public async Task GrantedWindows_StayWithinTheBudget_AndNoneIsZero()
	{
		const int CHANNELS = 8;
		const long BUDGET = 1024 * 1024;
		AcceptingChannelHandler handler = new();
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [handler],
			Limits = new() { MaximumChannels = CHANNELS, MaximumBufferedBytes = BUDGET },
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		long granted = 0;
		uint last = 0;

		for (uint index = 0; index < CHANNELS; index++)
		{
			(uint number, uint window) = await OpenAsync(peer, index);
			last = number;
			Assert.InRange(window, 1u, (uint)BUDGET);
			granted += window;
		}

		Assert.InRange(granted, CHANNELS, BUDGET);

		// A channel that is gone gives its share back to the next one.
		await peer.SendAsync(ConnectionWire.Close(last));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, CHANNELS - 1);
		(_, uint again) = await OpenAsync(peer, CHANNELS);
		Assert.InRange(again, 1u, (uint)BUDGET);
	}

	[Fact]
	[Trait("Case", "TC-CONN-020")]
	public async Task ClosedChannelWithUnreadData_KeepsItsPlace_UntilItIsRead()
	{
		SshConnectionOptions options = new() { ChannelHandlers = [new AcceptingChannelHandler()], Limits = new() { MaximumChannels = 1 } };
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync();
		await peer.SendTogetherAsync(ConnectionWire.Data(number, "unread"u8), ConnectionWire.Close(number));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);

		await peer.OpenRefusedAsync(SshChannelOpenFailureReason.ResourceShortage, peerChannel: 8);
		await channel.Stream.ReadExactlyAsync(new byte[6], peer.Token);

		await peer.OpenFromPeerAsync(peerChannel: 9);
	}

	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task OpensWaitingForAnAnswer_AreBounded()
	{
		SshConnectionOptions options = new()
		{
			ChannelHandlers = [new SilentHandler()],
			Limits = new() { MaximumPendingChannelOpens = 2 },
		};
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: options);

		await peer.SendAsync(ConnectionWire.Open(SshChannelTypes.SESSION, 1, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));
		await peer.SendAsync(ConnectionWire.Open(SshChannelTypes.SESSION, 2, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));

		await peer.OpenRefusedAsync(SshChannelOpenFailureReason.ResourceShortage, peerChannel: 3);
	}

	[Fact]
	[Trait("Case", "TC-CONN-033")]
	public async Task RefusalOfThePeer_ReachesTheOpener()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		Task<ISshChannel> open = peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: peer.Token).AsTask();
		PeerDataReader request = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN);
		request.ReadText();

		await peer.SendAsync(new PeerDataWriter()
			.WriteByte(SshMessageNumbers.CHANNEL_OPEN_FAILURE)
			.WriteUInt32(request.ReadUInt32())
			.WriteUInt32((uint)SshChannelOpenFailureReason.ConnectFailed)
			.WriteString("no route")
			.WriteString(string.Empty)
			.ToArray());

		SshChannelOpenException refusal = await Assert.ThrowsAsync<SshChannelOpenException>(() => open);
		Assert.Equal(SshChannelOpenFailureReason.ConnectFailed, refusal.FailureReason);
		Assert.Equal("no route", refusal.Description);
	}

	[Fact]
	[Trait("Case", "TC-CONN-022")]
	public async Task CancelledOpen_IsClosedOnceThePeerConfirmsIt()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(peer.Token);
		Task<ISshChannel> open = peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: abandon.Token).AsTask();
		PeerDataReader request = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN);
		request.ReadText();
		uint number = request.ReadUInt32();

		await abandon.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => open);
		await peer.SendAsync(ConnectionWire.Confirmation(number, ConnectionPeer.PEER_CHANNEL, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));

		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, ConnectionPeer.PEER_CHANNEL);
	}

	[Fact]
	[Trait("Case", "TC-CONN-029")]
	public async Task SecondConfirmation_Disconnects()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(_, uint number) = await peer.OpenFromSutAsync();

		await peer.SendAsync(ConnectionWire.Confirmation(number, ConnectionPeer.PEER_CHANNEL, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-CONN-008")]
	public async Task CancelledWrite_SendsNothingLater_AndTheChannelStaysUsable()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync(window: 0);
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(peer.Token);
		Task write = channel.Stream.WriteAsync("first"u8.ToArray(), abandon.Token).AsTask();
		await peer.ExpectSilenceAsync();

		await abandon.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => write);
		await peer.SendAsync(ConnectionWire.WindowAdjust(number, 100));
		await channel.Stream.WriteAsync("next"u8.ToArray(), peer.Token);

		PeerDataReader data = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_DATA, ConnectionPeer.PEER_CHANNEL);
		Assert.Equal("next", data.ReadText());
	}

	[Fact]
	[Trait("Case", "TC-CONN-024")]
	public async Task Close_EndsAPendingRead()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, _) = await peer.OpenFromSutAsync();
		Task read = channel.Stream.ReadExactlyAsync(new byte[1], peer.Token).AsTask();

		await channel.DisposeAsync();

		await Assert.ThrowsAsync<ObjectDisposedException>(() => read);
	}

	[Fact]
	[Trait("Case", "TC-CONN-037")]
	public async Task DataBeforeTheDisconnect_IsDelivered_AndThenTheReadFails()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync();
		(ISshChannel channel, uint number) = await peer.OpenFromSutAsync();
		byte[] disconnect = new PeerDataWriter()
			.WriteByte(SshMessageNumbers.DISCONNECT)
			.WriteUInt32((uint)SshDisconnectReason.ByApplication)
			.WriteString("bye")
			.WriteString(string.Empty)
			.ToArray();

		await peer.SendTogetherAsync(ConnectionWire.Data(number, "kept"u8), disconnect);
		await peer.Connection.Closed.WaitAsync(peer.Token);

		byte[] received = new byte[4];
		await channel.Stream.ReadExactlyAsync(received, peer.Token);
		Assert.Equal("kept", Encoding.UTF8.GetString(received));
		await Assert.ThrowsAsync<SshDisconnectedException>(() => channel.Stream.ReadExactlyAsync(received, peer.Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CONN-036")]
	public async Task RequestsOfAPeerThatDoesNotRead_EndTheConnection()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		session.SutEnd.Outgoing.Capacity = 1024;
		await using SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions());
		byte[] request = ConnectionWire.GlobalRequest("flood@goldbull.test", wantReply: true);

		// Each request costs a reply, and none is read: the queue of replies is bounded.
		for (int sent = 0; sent < 6000 && !connection.Closed.IsCompleted; sent++)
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

		await connection.Closed.WaitAsync(session.Token);
	}

	private static async Task<(uint Number, uint Window)> OpenAsync(ConnectionPeer peer, uint sender)
	{
		await peer.SendAsync(ConnectionWire.Open(SshChannelTypes.SESSION, sender, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));
		PeerDataReader confirmation = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION, sender);
		uint number = confirmation.ReadUInt32();

		return (number, confirmation.ReadUInt32());
	}

	/// <summary>Never answers an open, until the connection ends.</summary>
	private sealed class SilentHandler : ISshChannelHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
	}

	// RFC 4254 section 5.1 has no way to withdraw an open: the number waits for the answer, the place does not.
	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task GivenUpOpen_FreesItsPlaceAtOnce()
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { Limits = new() { MaximumChannels = 1 } });
		uint first = await GiveUpAsync(peer);

		(ISshChannel second, _) = await peer.OpenFromSutAsync(peerChannel: 9);

		await peer.SendAsync(ConnectionWire.Confirmation(first, 8, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));
		await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, 8u);
		await peer.SendAsync(ConnectionWire.Close(first));
		await peer.ExpectSilenceAsync();
		await Assert.ThrowsAsync<SshChannelOpenException>(() => peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: peer.Token).AsTask());
		Assert.False(second.Closed.IsCompleted);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-CONN-019")]
	public async Task UnansweredGivenUpOpens_HoldPlacesAgain_OnceThereAreAsManyAsPlaces(bool refused)
	{
		await using ConnectionPeer peer = await ConnectionPeer.StartAsync(options: new() { Limits = new() { MaximumChannels = 1 } });
		uint first = await GiveUpAsync(peer);
		uint second = await GiveUpAsync(peer);

		SshChannelOpenException full = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: peer.Token).AsTask());
		Assert.Contains(nameof(SshLimits.MaximumChannels), full.Message, StringComparison.Ordinal);

		// An answer to the first makes room for another to be forgotten, and the second's gives back its place.
		foreach ((uint number, uint theirs) in new[] { (first, 8u), (second, 9u) })
		{
			if (refused)
			{
				await peer.SendAsync(ConnectionWire.OpenFailure(number));
			}
			else
			{
				await peer.SendAsync(ConnectionWire.Confirmation(number, theirs, ConnectionPeer.WINDOW, ConnectionPeer.PACKET));
				await peer.ExpectAsync(SshMessageNumbers.CHANNEL_CLOSE, theirs);
				await peer.SendAsync(ConnectionWire.Close(number));
			}
		}

		await peer.ExpectSilenceAsync();
		uint third = await GiveUpAsync(peer);
		await peer.OpenFromSutAsync();
		Assert.NotEqual(first, third);
	}

	// Opens a channel from this side and gives up before the peer answers; returns the number.
	private static async Task<uint> GiveUpAsync(ConnectionPeer peer)
	{
		using CancellationTokenSource abandon = CancellationTokenSource.CreateLinkedTokenSource(peer.Token);
		Task<ISshChannel> open = peer.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: abandon.Token).AsTask();
		PeerDataReader request = await peer.ExpectAsync(SshMessageNumbers.CHANNEL_OPEN);
		request.ReadText();
		uint number = request.ReadUInt32();
		await abandon.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => open);

		return number;
	}
}
