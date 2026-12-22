// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

namespace GoldBull.Ssh.Agent.Doubles;

/// <summary>The message numbers of the agent protocol (RFC 9987 section 8.1).</summary>
internal static class AgentNumbers
{
	public const byte FAILURE = 5;
	public const byte SUCCESS = 6;
	public const byte REQUEST_IDENTITIES = 11;
	public const byte IDENTITIES_ANSWER = 12;
	public const byte SIGN_REQUEST = 13;
	public const byte SIGN_RESPONSE = 14;
	public const byte ADD_IDENTITY = 17;
	public const byte REMOVE_IDENTITY = 18;
	public const byte REMOVE_ALL_IDENTITIES = 19;
	public const byte ADD_SMARTCARD_KEY = 20;
	public const byte REMOVE_SMARTCARD_KEY = 21;
	public const byte LOCK = 22;
	public const byte UNLOCK = 23;
	public const byte ADD_ID_CONSTRAINED = 25;
	public const byte ADD_SMARTCARD_KEY_CONSTRAINED = 26;
	public const byte EXTENSION = 27;
	public const byte EXTENSION_FAILURE = 28;
	public const byte EXTENSION_RESPONSE = 29;
}

/// <summary>One agent message without its length field.</summary>
internal sealed record AgentMessage(byte Type, byte[] Contents)
{
	/// <summary>Gets the message as it travels, length field included.</summary>
	public byte[] Frame
	{
		get
		{
			byte[] frame = new byte[5 + Contents.Length];
			BinaryPrimitives.WriteInt32BigEndian(frame, 1 + Contents.Length);
			frame[4] = Type;
			Contents.CopyTo(frame, 5);

			return frame;
		}
	}
}

/// <summary>One end of an agent connection that speaks the messages itself (RFC 9987 section 5).</summary>
internal sealed class AgentWire(ISshDuplex connection) : IAsyncDisposable
{
	public ISshDuplex Connection => connection;

	public ValueTask SendBytesAsync(byte[] bytes, CancellationToken cancellationToken) =>
		connection.Stream.WriteAsync(bytes, cancellationToken);

	public ValueTask SendAsync(byte type, CancellationToken cancellationToken, PeerDataWriter? contents = null) =>
		SendBytesAsync(new AgentMessage(type, contents?.ToArray() ?? []).Frame, cancellationToken);

	/// <summary>Sends one request and returns its reply.</summary>
	public async Task<AgentMessage> RequestAsync(byte type, CancellationToken cancellationToken, PeerDataWriter? contents = null)
	{
		await SendAsync(type, cancellationToken, contents);

		return await ReceiveAsync(cancellationToken);
	}

	public async Task<AgentMessage> ReceiveAsync(CancellationToken cancellationToken)
	{
		byte[] length = new byte[4];
		await connection.Stream.ReadExactlyAsync(length, cancellationToken);
		byte[] message = new byte[BinaryPrimitives.ReadInt32BigEndian(length)];
		await connection.Stream.ReadExactlyAsync(message, cancellationToken);

		return new AgentMessage(message[0], message[1..]);
	}

	/// <summary>Waits until the other side closes and fails when it sends something instead.</summary>
	public async Task ClosedByPeerAsync(CancellationToken cancellationToken)
	{
		try
		{
			Assert.Equal(0, await connection.Stream.ReadAsync(new byte[1], cancellationToken));
		}
		catch (IOException)
		{
			// An aborted connection fails the read; it is closed all the same.
		}
	}

	public ValueTask DisposeAsync() => connection.DisposeAsync();
}
