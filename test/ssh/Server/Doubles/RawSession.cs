// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>
/// Session channels driven message by message (RFC 4254 section 5) over an authenticated transport without a connection
/// layer, so that a test sees exactly what the server sends and in which order.
/// </summary>
internal sealed class RawSession
{
	private const uint WINDOW = 1024 * 1024;
	private const uint PACKET = 32 * 1024;

	private readonly ClientPeer _peer;
	private readonly uint _local;
	private readonly uint _remote;

	private RawSession(ClientPeer peer, uint local, uint remote)
	{
		_peer = peer;
		_local = local;
		_remote = remote;
	}

	/// <summary>Opens a <c>session</c> channel with the number <paramref name="local"/> on the client side.</summary>
	public static async Task<RawSession> OpenAsync(ClientPeer peer, CancellationToken cancellationToken, uint local = 0)
	{
		byte[] open = new PeerDataWriter().WriteString("session").WriteUInt32(local).WriteUInt32(WINDOW).WriteUInt32(PACKET).ToArray();
		await peer.Transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_OPEN, open), cancellationToken);
		SshMessage answer;

		do
		{
			answer = await peer.ReceiveAsync(cancellationToken);
		}
		while (answer.Number == SshMessageNumbers.GLOBAL_REQUEST);

		Assert.Equal(SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION, answer.Number);
		PeerDataReader reader = new(answer.Body);
		reader.ReadUInt32();

		return new RawSession(peer, local, reader.ReadUInt32());
	}

	public Task RequestAsync(string name, bool wantReply, CancellationToken cancellationToken, Action<PeerDataWriter>? data = null)
	{
		PeerDataWriter body = new PeerDataWriter().WriteUInt32(_remote).WriteString(name).WriteBoolean(wantReply);
		data?.Invoke(body);

		return SendAsync(SshMessageNumbers.CHANNEL_REQUEST, body, cancellationToken);
	}

	public Task WriteAsync(byte[] data, CancellationToken cancellationToken) =>
		SendAsync(SshMessageNumbers.CHANNEL_DATA, new PeerDataWriter().WriteUInt32(_remote).WriteString(data), cancellationToken);

	public Task CloseAsync(CancellationToken cancellationToken) =>
		SendAsync(SshMessageNumbers.CHANNEL_CLOSE, new PeerDataWriter().WriteUInt32(_remote), cancellationToken);

	/// <summary>
	/// Reads until the server closes this channel and returns what it sent for it, window adjustments left out.
	/// Messages for other channels are passed over.
	/// </summary>
	public async Task<IReadOnlyList<SshMessage>> UntilClosedAsync(CancellationToken cancellationToken)
	{
		List<SshMessage> seen = [];

		while (true)
		{
			SshMessage message = await NextAsync(cancellationToken);
			seen.Add(message);

			if (message.Number == SshMessageNumbers.CHANNEL_CLOSE)
			{
				return seen;
			}
		}
	}

	/// <summary>Returns the next message for this channel that is not a window adjustment.</summary>
	public async Task<SshMessage> NextAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			SshMessage message = await _peer.ReceiveAsync(cancellationToken);

			if (message.Number is > SshMessageNumbers.CHANNEL_WINDOW_ADJUST and <= SshMessageNumbers.CHANNEL_FAILURE
				&& new PeerDataReader(message.Body).ReadUInt32() == _local)
			{
				// The body is only valid until the next receive.
				return new SshMessage(message.Number, message.Body.ToArray());
			}
		}
	}

	private Task SendAsync(byte number, PeerDataWriter body, CancellationToken cancellationToken) =>
		_peer.Transport.SendAsync(new SshMessage(number, body.ToArray()), cancellationToken).AsTask();
}
