// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>
/// The connection protocol written by hand on a transport, so that a test can do what no library client would, such as
/// leaving a CHANNEL_CLOSE unanswered or sending past a window.
/// </summary>
internal sealed class RawChannels(SshTransport transport, CancellationToken cancellationToken)
{
	public const uint WINDOW = 1024 * 1024;
	public const int PACKET = 32 * 1024;

	private uint _next;

	/// <summary>Gets the bytes the server has granted over all channels, window adjustments included.</summary>
	public long Granted { get; private set; }

	/// <summary>Sends an open and returns the number of the channel.</summary>
	public async Task<uint> SendOpenAsync(string type = "session")
	{
		uint number = _next++;
		await SendAsync(SshMessageNumbers.CHANNEL_OPEN, new PeerDataWriter().WriteString(type).WriteUInt32(number).WriteUInt32(WINDOW).WriteUInt32(PACKET));

		return number;
	}

	/// <summary>Opens a channel and returns the server's answer.</summary>
	public async Task<RawOpen> OpenAsync(string type = "session")
	{
		uint number = await SendOpenAsync(type);
		SshMessage answer = await NextAsync(SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION, SshMessageNumbers.CHANNEL_OPEN_FAILURE);
		PeerDataReader reader = new(answer.Body);
		Assert.Equal(number, reader.ReadUInt32());

		if (answer.Number == SshMessageNumbers.CHANNEL_OPEN_FAILURE)
		{
			return new RawOpen(false, 0, 0, (SshChannelOpenFailureReason)reader.ReadUInt32());
		}

		uint server = reader.ReadUInt32();
		uint window = reader.ReadUInt32();
		Granted += window;

		return new RawOpen(true, server, window, default);
	}

	public Task ExecAsync(uint channel, string command, bool wantReply = false) =>
		SendAsync(SshMessageNumbers.CHANNEL_REQUEST, new PeerDataWriter().WriteUInt32(channel).WriteString("exec").WriteBoolean(wantReply).WriteString(command));

	public Task DataAsync(uint channel, int count) =>
		SendAsync(SshMessageNumbers.CHANNEL_DATA, new PeerDataWriter().WriteUInt32(channel).WriteString(new byte[count]));

	public Task ExtendedDataAsync(uint channel, int count) =>
		SendAsync(SshMessageNumbers.CHANNEL_EXTENDED_DATA, new PeerDataWriter().WriteUInt32(channel).WriteUInt32(1).WriteString(new byte[count]));

	public Task CloseAsync(uint channel) => SendAsync(SshMessageNumbers.CHANNEL_CLOSE, new PeerDataWriter().WriteUInt32(channel));

	public Task GlobalAsync(string name, bool wantReply, uint? data = null)
	{
		PeerDataWriter body = new PeerDataWriter().WriteString(name).WriteBoolean(wantReply);

		return SendAsync(SshMessageNumbers.GLOBAL_REQUEST, data is uint value ? body.WriteUInt32(value) : body);
	}

	/// <summary>Returns the next message of one of the numbers, counting window adjustments and skipping the rest.</summary>
	public async Task<SshMessage> NextAsync(params byte[] numbers)
	{
		while (true)
		{
			SshMessage message = await transport.ReceiveAsync(cancellationToken);

			if (message.Number == SshMessageNumbers.CHANNEL_WINDOW_ADJUST)
			{
				Granted += BinaryPrimitives.ReadUInt32BigEndian(message.Body.Span[4..]);
			}

			if (numbers.Contains(message.Number))
			{
				return message;
			}
		}
	}

	private Task SendAsync(byte number, PeerDataWriter body) =>
		transport.SendAsync(new SshMessage(number, body.ToArray()), cancellationToken).AsTask();
}

/// <summary>The answer to a channel open.</summary>
internal sealed record RawOpen(bool Confirmed, uint Channel, uint Window, SshChannelOpenFailureReason Reason);
