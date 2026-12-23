// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The messages as they travel: a length, a type and the contents.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 section 3.
/// </para>
/// </remarks>
internal static class SshAgentFrames
{
	/// <summary>Reads one message, or <see langword="null"/> when the stream ends or the length is not one to read.</summary>
	/// <remarks>
	/// The message holds the type and the contents and can carry a private key or a passphrase, so the caller clears it.
	/// The buffer is pinned: the garbage collector leaves no copy of it behind.
	/// </remarks>
	public static async ValueTask<byte[]?> ReadAsync(Stream stream, int maximumLength, Action<uint>? refused, CancellationToken cancellationToken)
	{
		byte[] header = new byte[sizeof(uint)];

		if (await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false) < header.Length)
		{
			return null;
		}

		uint length = BinaryPrimitives.ReadUInt32BigEndian(header);

		if (length == 0 || length > maximumLength)
		{
			refused?.Invoke(length);

			return null;
		}

		byte[] message = GC.AllocateArray<byte>((int)length, pinned: true);
		bool read = false;

		try
		{
			await stream.ReadExactlyAsync(message, cancellationToken).ConfigureAwait(false);
			read = true;

			return message;
		}
		finally
		{
			if (!read)
			{
				CryptographicOperations.ZeroMemory(message);
			}
		}
	}

	/// <summary>Writes a message that has its type as its first byte.</summary>
	public static async ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> message, CancellationToken cancellationToken)
	{
		// The length and the message go out as one write, so that a peer that reads in one call gets both.
		byte[] frame = GC.AllocateArray<byte>(sizeof(uint) + message.Length, pinned: true);

		try
		{
			BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)message.Length);
			message.Span.CopyTo(frame.AsSpan(sizeof(uint)));
			await stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
			await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(frame);
		}
	}

	/// <summary>Makes a message of a type and one string.</summary>
	public static byte[] Message(byte type, ReadOnlySpan<byte> value)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteByte(type);
		writer.WriteString(value);

		return buffer.WrittenSpan.ToArray();
	}
}
