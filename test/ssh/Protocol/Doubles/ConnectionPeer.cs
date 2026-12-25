// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// A connection under test and the scripted peer that speaks the connection messages to it. User authentication is
/// left out: the connection starts on the transport right after the key exchange.
/// </summary>
internal sealed class ConnectionPeer : IAsyncDisposable
{
	public const uint PEER_CHANNEL = 7;
	public const uint WINDOW = 1024 * 1024;
	public const uint PACKET = 32 * 1024;

	private const string BARRIER = "barrier@goldbull.test";

	private readonly PeerSession _session;
	private readonly SshTransport _transport;

	private ConnectionPeer(PeerSession session, SshTransport transport, SshConnection connection)
	{
		_session = session;
		_transport = transport;
		Connection = connection;
	}

	public SshConnection Connection { get; }

	public CancellationToken Token => _session.Token;

	/// <summary>Starts a connection.</summary>
	/// <param name="sutIsServer">The side of the connection under test.</param>
	/// <param name="options">The options of the connection under test.</param>
	/// <param name="ownExtensions">The extensions the side under test sends.</param>
	/// <param name="peerExtension">The one extension the peer sends.</param>
	/// <param name="limits">The limits of the transport under test.</param>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned peer owns the session, and a failed start disposes it.")]
	public static async Task<ConnectionPeer> StartAsync(
		bool sutIsServer = true,
		SshConnectionOptions? options = null,
		IReadOnlyList<ISshExtension>? ownExtensions = null,
		(string Name, string Value)? peerExtension = null,
		SshLimits? limits = null,
		ILogger? log = null)
	{
		PeerSession session = new();

		try
		{
			PeerKexInit init = ownExtensions is null && peerExtension is null ? new() : PeerKexInit.With(sutIsServer ? "ext-info-c" : "ext-info-s");
			SshTransport transport;

			if (sutIsServer)
			{
				SshServerTransportOptions server = PeerSession.ServerOptions();
				server.Extensions = ownExtensions ?? [];
				server.Limits = limits ?? new();
				server.Logger = log;
				transport = await session.ConnectServerAsync(server, init);
			}
			else
			{
				SshClientTransportOptions client = PeerSession.ClientOptions();
				client.Extensions = ownExtensions ?? [];
				client.Limits = limits ?? new();
				client.Logger = log;
				transport = await session.ConnectClientAsync(client, init);
			}

			if (peerExtension is { } extension)
			{
				await session.SendAsync(ConnectionWire.ExtensionInfo(extension.Name, extension.Value));
			}

			return new ConnectionPeer(session, transport, SshConnection.Start(transport, options ?? new SshConnectionOptions()));
		}
		catch
		{
			await session.DisposeAsync();

			throw;
		}
	}

	public Task SendAsync(byte[] payload) => _session.SendAsync(payload);

	/// <summary>Takes this side's KEXINIT and runs the exchange it started as the peer.</summary>
	public async Task AnswerKeyExchangeAsync(bool sutIsServer)
	{
		await _session.ReadKexInitAsync();
		await _session.SendAsync(new PeerKexInit().ToPayload());
		await _session.RunMethodAsync(sutIsServer);
	}

	/// <summary>Takes from here on only so many unread bytes of the side under test, whose writing then waits.</summary>
	public void StopTaking(int capacity) => _session.SutEnd.Outgoing.Capacity = capacity;

	/// <summary>Cuts the carrier without a word, as a failing network does.</summary>
	public ValueTask DropAsync() => _session.Peer.DisposeAsync();

	/// <summary>Sends several packets in one write.</summary>
	public async Task SendTogetherAsync(params byte[][] payloads) =>
		await _session.Peer.SendBytesAsync((byte[])[.. payloads.SelectMany(static payload => new PeerPacketFrame { Payload = payload }.ToArray())], Token);

	/// <summary>Reads the next packet of the connection under test; extension information is passed over.</summary>
	public async Task<byte[]> ReadAsync()
	{
		byte[] payload = await _session.ReadAsync();

		while (payload[0] == SshMessageNumbers.EXT_INFO)
		{
			payload = await _session.ReadAsync();
		}

		return payload;
	}

	/// <summary>Reads the next packet, checks its number and returns a reader of what follows it.</summary>
	public async Task<PeerDataReader> ExpectAsync(byte message)
	{
		PeerDataReader reader = new(await ReadAsync());
		Assert.Equal(message, reader.ReadByte());

		return reader;
	}

	/// <summary>Reads a packet for one channel of the peer.</summary>
	public async Task<PeerDataReader> ExpectAsync(byte message, uint recipient)
	{
		PeerDataReader reader = await ExpectAsync(message);
		Assert.Equal(recipient, reader.ReadUInt32());

		return reader;
	}

	/// <summary>
	/// Checks that the connection under test has nothing to say: the next packet answers a global request sent now.
	/// </summary>
	public async Task ExpectSilenceAsync()
	{
		await SendAsync(ConnectionWire.GlobalRequest(BARRIER, wantReply: true));
		await ExpectAsync(SshMessageNumbers.REQUEST_FAILURE);
	}

	/// <summary>Expects SSH_MSG_DISCONNECT, after channel closes that may be on their way.</summary>
	public async Task<string> ExpectDisconnectAsync(SshDisconnectReason reason)
	{
		byte[] payload = await ReadAsync();

		while (payload[0] == SshMessageNumbers.CHANNEL_CLOSE)
		{
			payload = await ReadAsync();
		}

		PeerDataReader disconnect = new(payload);
		Assert.Equal(SshMessageNumbers.DISCONNECT, disconnect.ReadByte());
		Assert.Equal((uint)reason, disconnect.ReadUInt32());
		string description = disconnect.ReadText();
		Assert.Empty(await _session.Peer.ReadToEndAsync(Token));

		return description;
	}

	/// <summary>Opens a channel from the peer and returns the number the side under test gave it.</summary>
	public async Task<uint> OpenFromPeerAsync(uint window = WINDOW, uint maximumPacket = PACKET, string channelType = SshChannelTypes.SESSION, uint peerChannel = PEER_CHANNEL)
	{
		await SendAsync(ConnectionWire.Open(channelType, peerChannel, window, maximumPacket));

		return (await ExpectAsync(SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION, peerChannel)).ReadUInt32();
	}

	/// <summary>Opens a channel from the peer and expects it to be refused with a reason.</summary>
	public async Task<PeerDataReader> OpenRefusedAsync(SshChannelOpenFailureReason reason, uint maximumPacket = PACKET, string channelType = SshChannelTypes.SESSION, uint peerChannel = PEER_CHANNEL)
	{
		await SendAsync(ConnectionWire.Open(channelType, peerChannel, WINDOW, maximumPacket));
		PeerDataReader failure = await ExpectAsync(SshMessageNumbers.CHANNEL_OPEN_FAILURE, peerChannel);
		Assert.Equal((uint)reason, failure.ReadUInt32());

		return failure;
	}

	/// <summary>Opens a channel from the side under test and confirms it.</summary>
	public async Task<(ISshChannel Channel, uint Number)> OpenFromSutAsync(
		uint window = WINDOW,
		uint maximumPacket = PACKET,
		SshChannelOptions? options = null,
		string channelType = SshChannelTypes.SESSION,
		uint peerChannel = PEER_CHANNEL)
	{
		Task<ISshChannel> channel = Connection.OpenChannelAsync(channelType, options, Token).AsTask();
		PeerDataReader open = await ExpectAsync(SshMessageNumbers.CHANNEL_OPEN);
		Assert.Equal(channelType, open.ReadText());
		uint number = open.ReadUInt32();
		await SendAsync(ConnectionWire.Confirmation(number, peerChannel, window, maximumPacket));

		return (await channel, number);
	}

	/// <summary>
	/// Reads data packets for a channel of the peer until they hold <paramref name="total"/> bytes; returns the length of
	/// each.
	/// </summary>
	public async Task<List<int>> ReadDataAsync(int total, uint peerChannel = PEER_CHANNEL)
	{
		List<int> lengths = [];

		while (lengths.Sum() < total)
		{
			PeerDataReader data = new(await ReadAsync());
			byte message = data.ReadByte();
			Assert.True(message is SshMessageNumbers.CHANNEL_DATA or SshMessageNumbers.CHANNEL_EXTENDED_DATA, $"Message {message} is not data.");
			Assert.Equal(peerChannel, data.ReadUInt32());

			if (message == SshMessageNumbers.CHANNEL_EXTENDED_DATA)
			{
				data.ReadUInt32();
			}

			lengths.Add(data.ReadString().Length);
		}

		return lengths;
	}

	public async ValueTask DisposeAsync()
	{
		await Connection.DisposeAsync();
		await _transport.DisposeAsync();
		await _session.DisposeAsync();
	}
}
