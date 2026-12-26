// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;

using GoldBull.Ssh.Protocol;

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>The header of a message: the length of its body, its type and its correlation number.</summary>
/// <param name="Length">The bytes of the body.</param>
/// <param name="Type">The message type.</param>
/// <param name="Correlation">The number that joins a reply to its request.</param>
internal readonly record struct SshMonitorHeader(int Length, SshMonitorMessageType Type, uint Correlation);

/// <summary>Frames messages: uint32 body length, byte type, uint32 correlation, body.</summary>
/// <remarks>
/// <para>
/// The header is judged before any byte of the body is read: an unknown type, a type the other side may not send or a
/// length beyond the maximum of the type ends the reading without a buffer for it. A body must be read to its last byte.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshMonitorCodec
{
	public const int HEADER_LENGTH = 9;

	/// <summary>Writes one message with its header.</summary>
	/// <param name="message">The message.</param>
	/// <param name="output">Where it goes.</param>
	/// <exception cref="SshException">Thrown when a field or the body is beyond its maximum.</exception>
	public static void Write(SshMonitorMessage message, IBufferWriter<byte> output)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(output);
		SshMonitorKind kind = SshMonitorCatalog.Find(message.Type)!;
		ArrayBufferWriter<byte> body = new();

		try
		{
			message.Serialize(new SshMonitorWire(body));

			if (body.WrittenCount > kind.MaximumBody)
			{
				throw SshMonitorWire.Malformed("A message is longer than its type may be.");
			}

			Span<byte> header = output.GetSpan(HEADER_LENGTH);
			BinaryPrimitives.WriteUInt32BigEndian(header, (uint)body.WrittenCount);
			header[sizeof(uint)] = (byte)message.Type;
			BinaryPrimitives.WriteUInt32BigEndian(header[(sizeof(uint) + 1)..], message.Correlation);
			output.Advance(HEADER_LENGTH);
			output.Write(body.WrittenSpan);
		}
		finally
		{
			// A body may hold a password or a secret.
			body.Clear();
		}
	}

	/// <summary>Reads and judges a header.</summary>
	/// <param name="header">The <see cref="HEADER_LENGTH"/> bytes of the header.</param>
	/// <param name="from">Who sent it.</param>
	/// <returns>The header.</returns>
	/// <exception cref="SshException">Thrown when the header cannot be accepted.</exception>
	public static SshMonitorHeader ReadHeader(ReadOnlySpan<byte> header, SshMonitorSender from)
	{
		if (header.Length != HEADER_LENGTH)
		{
			throw SshMonitorWire.Malformed("A header is not whole.");
		}

		uint length = BinaryPrimitives.ReadUInt32BigEndian(header);
		SshMonitorMessageType type = (SshMonitorMessageType)header[sizeof(uint)];

		if (SshMonitorCatalog.Find(type) is not { } kind || (kind.Sender & from) == 0)
		{
			throw SshMonitorWire.Malformed("A message type is unknown or not for this sender.");
		}

		// Compared as unsigned, so that a length with the top bit set is not read as negative.
		return length <= (uint)kind.MaximumBody
			? new SshMonitorHeader((int)length, type, BinaryPrimitives.ReadUInt32BigEndian(header[(sizeof(uint) + 1)..]))
			: throw SshMonitorWire.Malformed("A message is longer than its type may be.");
	}

	/// <summary>Reads the body of a message.</summary>
	/// <param name="header">A header that <see cref="ReadHeader"/> returned.</param>
	/// <param name="body">The body.</param>
	/// <returns>The message.</returns>
	/// <exception cref="SshException">Thrown when the body cannot be accepted.</exception>
	public static SshMonitorMessage Decode(SshMonitorHeader header, ReadOnlyMemory<byte> body)
	{
		if (body.Length != header.Length || SshMonitorCatalog.Find(header.Type) is not { } kind)
		{
			throw SshMonitorWire.Malformed("A body does not fit its header.");
		}

		SshMonitorMessage message = kind.Create();
		message.Correlation = header.Correlation;
		ReadBody(message, body);

		return message;
	}

	/// <summary>Reads a body into a message, which is erased when the body is refused.</summary>
	/// <param name="message">The empty message.</param>
	/// <param name="body">The body.</param>
	/// <exception cref="SshException">Thrown when the body cannot be accepted.</exception>
	public static void ReadBody(SshMonitorMessage message, ReadOnlyMemory<byte> body)
	{
		ArgumentNullException.ThrowIfNull(message);
		bool read = false;

		try
		{
			SshMonitorWire wire = new(body);
			message.Serialize(wire);
			read = wire.Remaining == 0 ? true : throw SshMonitorWire.Malformed("Bytes are left after a message.");
		}
		finally
		{
			if (!read)
			{
				message.Erase();
			}
		}
	}

	/// <summary>Reads the next message of a stream.</summary>
	/// <param name="stream">The channel to the other process.</param>
	/// <param name="from">Who is at the other end.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the message, or <see langword="null"/> at the end.</returns>
	/// <exception cref="SshException">Thrown when what arrives cannot be accepted.</exception>
	public static async ValueTask<SshMonitorMessage?> ReadAsync(Stream stream, SshMonitorSender from, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(stream);
		byte[] start = new byte[HEADER_LENGTH];
		int read = await stream.ReadAtLeastAsync(start, HEADER_LENGTH, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		if (read == 0)
		{
			return null;
		}

		SshMonitorHeader header = ReadHeader(start.AsSpan(0, read), from);
		byte[] body = ArrayPool<byte>.Shared.Rent(header.Length);

		try
		{
			read = await stream.ReadAtLeastAsync(body.AsMemory(0, header.Length), header.Length, throwOnEndOfStream: false, cancellationToken)
				.ConfigureAwait(false);

			return read == header.Length
				? Decode(header, body.AsMemory(0, header.Length))
				: throw SshMonitorWire.Malformed("A message is cut off.");
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(body, clearArray: true);
		}
	}
}
