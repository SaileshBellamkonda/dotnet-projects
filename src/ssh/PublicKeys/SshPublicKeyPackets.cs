// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The packets of the public key subsystem: a length, a name and the data of the name.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 3.2.
/// </para>
/// </remarks>
internal static class SshPublicKeyPackets
{
	private const int LENGTH_SIZE = sizeof(uint);

	/// <summary>Reads one packet.</summary>
	/// <returns>The packet without its length, or <see langword="null"/> at the end of the stream.</returns>
	/// <exception cref="SshException">Thrown, before the body is read, when the packet is longer than the limit.</exception>
	public static async ValueTask<byte[]?> ReadAsync(Stream stream, int maximumLength, CancellationToken cancellationToken)
	{
		byte[] header = new byte[LENGTH_SIZE];
		int read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		if (read == 0)
		{
			return null;
		}

		if (read < header.Length)
		{
			throw new SshException("A packet of the public key subsystem ends early.");
		}

		uint length = BinaryPrimitives.ReadUInt32BigEndian(header);

		if (length > (uint)maximumLength)
		{
			throw new SshException("A packet of the public key subsystem is longer than the limit.");
		}

		byte[] packet = new byte[length];
		await stream.ReadExactlyAsync(packet, cancellationToken).ConfigureAwait(false);

		return packet;
	}

	/// <summary>Starts a packet with its name.</summary>
	public static ArrayBufferWriter<byte> Start(string name)
	{
		ArrayBufferWriter<byte> packet = new();
		new SshDataWriter(packet).WriteString(name);

		return packet;
	}

	public static ArrayBufferWriter<byte> Version(int version)
	{
		ArrayBufferWriter<byte> packet = Start(SshPublicKeyWireNames.VERSION);
		new SshDataWriter(packet).WriteUInt32((uint)version);

		return packet;
	}

	public static ArrayBufferWriter<byte> Status(SshPublicKeyStatus status, string description)
	{
		ArrayBufferWriter<byte> packet = Start(SshPublicKeyWireNames.STATUS);
		SshDataWriter writer = new(packet);
		writer.WriteUInt32((uint)status);
		writer.WriteString(description);
		writer.WriteString("en");

		return packet;
	}

	public static async ValueTask WriteAsync(Stream stream, ArrayBufferWriter<byte> packet, CancellationToken cancellationToken)
	{
		byte[] bytes = new byte[LENGTH_SIZE + packet.WrittenCount];
		BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)packet.WrittenCount);
		packet.WrittenSpan.CopyTo(bytes.AsSpan(LENGTH_SIZE));
		await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}
}
