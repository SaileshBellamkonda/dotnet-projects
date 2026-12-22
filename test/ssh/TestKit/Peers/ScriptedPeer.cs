// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.TestKit.Peers;

/// <summary>
/// The other side of a connection, driven line by line and packet by packet by a test. It can play either role.
/// </summary>
/// <param name="connection">The end the peer reads and writes; the peer disposes it.</param>
/// <remarks>
/// <para>
/// It sends what the test says, valid or not, and does nothing on its own: no identification line, no answer and no
/// disconnect. What it reads as a packet must be a valid cleartext packet, so a test fails on a side under test that
/// frames wrongly. Encrypted packets are sent and read as bytes.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 4.2 and 6.
/// </para>
/// </remarks>
public sealed class ScriptedPeer(ISshDuplex connection) : IAsyncDisposable
{
	/// <summary>An identification line the peer can send, without its CR LF.</summary>
	public const string IDENTIFICATION = "SSH-2.0-ScriptedPeer_1.0";

	private const byte DISCONNECT_MESSAGE = 1;
	private const int MAXIMUM_PACKET_SIZE = 35000;
	private const int MINIMUM_PACKET_SIZE = 16;
	private const int MINIMUM_ALIGNMENT = 8;
	private const int MINIMUM_PADDING = 4;

	/// <summary>Sends bytes exactly as given.</summary>
	/// <param name="bytes">The bytes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the bytes are written.</returns>
	public ValueTask SendBytesAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken = default) =>
		connection.Stream.WriteAsync(bytes, cancellationToken);

	/// <summary>Sends a line in UTF-8 and ends it with CR LF.</summary>
	/// <param name="line">The line, such as <see cref="IDENTIFICATION"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the line is written.</returns>
	public ValueTask SendLineAsync(string line, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(line);

		return SendBytesAsync(Encoding.UTF8.GetBytes(line + "\r\n"), cancellationToken);
	}

	/// <summary>Sends a payload in a valid cleartext packet.</summary>
	/// <param name="payload">The message number and its fields.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the packet is written.</returns>
	public ValueTask SendPacketAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) =>
		SendPacketAsync(new PeerPacketFrame { Payload = payload }, cancellationToken);

	/// <summary>Sends a packet as the frame describes it.</summary>
	/// <param name="frame">The frame.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the packet is written.</returns>
	public ValueTask SendPacketAsync(PeerPacketFrame frame, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(frame);

		return SendBytesAsync(frame.ToArray(), cancellationToken);
	}

	/// <summary>Ends the peer's sending direction; it can still read.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the end of file is sent.</returns>
	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => connection.CompleteWritesAsync(cancellationToken);

	/// <summary>Reads one line.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the bytes up to and including the line feed.</returns>
	/// <exception cref="EndOfStreamException">Thrown when the stream ends before a line feed.</exception>
	public async ValueTask<byte[]> ReadLineAsync(CancellationToken cancellationToken = default)
	{
		List<byte> line = [];
		byte[] next = new byte[1];

		do
		{
			await connection.Stream.ReadExactlyAsync(next, cancellationToken).ConfigureAwait(false);
			line.Add(next[0]);
		}
		while (next[0] != (byte)'\n');

		return [.. line];
	}

	/// <summary>Reads an exact number of bytes.</summary>
	/// <param name="count">The number of bytes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the bytes.</returns>
	/// <exception cref="EndOfStreamException">Thrown when the stream ends first.</exception>
	public async ValueTask<byte[]> ReadBytesAsync(int count, CancellationToken cancellationToken = default)
	{
		byte[] bytes = new byte[count];
		await connection.Stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);

		return bytes;
	}

	/// <summary>Reads until the other side ends its sending direction.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns what was still to be read; empty at end of file.</returns>
	public async ValueTask<byte[]> ReadToEndAsync(CancellationToken cancellationToken = default)
	{
		using MemoryStream received = new();
		await connection.Stream.CopyToAsync(received, cancellationToken).ConfigureAwait(false);

		return received.ToArray();
	}

	/// <summary>Reads one cleartext packet.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the payload.</returns>
	/// <exception cref="EndOfStreamException">Thrown when the stream ends first.</exception>
	/// <exception cref="InvalidDataException">Thrown when the bytes are not a valid cleartext packet.</exception>
	public async ValueTask<byte[]> ReadPacketAsync(CancellationToken cancellationToken = default)
	{
		byte[] lengthField = await ReadBytesAsync(sizeof(uint), cancellationToken).ConfigureAwait(false);
		uint length = BinaryPrimitives.ReadUInt32BigEndian(lengthField);
		long size = sizeof(uint) + (long)length;

		if (size < MINIMUM_PACKET_SIZE || size > MAXIMUM_PACKET_SIZE || size % MINIMUM_ALIGNMENT != 0)
		{
			throw new InvalidDataException($"packet_length {length} does not give a valid packet size.");
		}

		byte[] rest = await ReadBytesAsync((int)length, cancellationToken).ConfigureAwait(false);
		int padding = rest[0];

		if (padding < MINIMUM_PADDING || padding > rest.Length - 1)
		{
			throw new InvalidDataException($"padding_length {padding} is not valid in a packet of {length} bytes.");
		}

		return rest[1..^padding];
	}

	/// <summary>Reads the next packet, which must be SSH_MSG_DISCONNECT.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the reason code.</returns>
	/// <exception cref="EndOfStreamException">Thrown when the stream ends first.</exception>
	/// <exception cref="InvalidDataException">Thrown when the next packet is another message or not valid.</exception>
	public async ValueTask<uint> ReadDisconnectAsync(CancellationToken cancellationToken = default)
	{
		PeerDataReader payload = new(await ReadPacketAsync(cancellationToken).ConfigureAwait(false));
		byte message = payload.ReadByte();

		return message == DISCONNECT_MESSAGE
			? payload.ReadUInt32()
			: throw new InvalidDataException($"Message {message} arrived where SSH_MSG_DISCONNECT was expected.");
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => connection.DisposeAsync();
}
