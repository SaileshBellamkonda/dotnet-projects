// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Recording;

/// <summary>Makes the bytes of headers and frames.</summary>
/// <remarks>Specification: RFC 4251 section 5.</remarks>
internal static class SshRecordingEncoding
{
	/// <summary>Makes the header of one part, its hash included.</summary>
	public static byte[] Header(SshRecordingContext session, string recordingId, DateTimeOffset started, int part, ReadOnlySpan<byte> previous)
	{
		ArrayBufferWriter<byte> metadata = new();
		SshDataWriter writer = new(metadata);
		writer.WriteString(recordingId);
		writer.WriteString(session.ConnectionId);
		writer.WriteString(session.UserName ?? string.Empty);
		writer.WriteString(session.RemoteEndPoint?.ToString() ?? string.Empty);
		writer.WriteString(session.Command ?? string.Empty);
		writer.WriteString(session.TerminalType ?? string.Empty);
		writer.WriteUInt32(session.Columns);
		writer.WriteUInt32(session.Rows);
		writer.WriteUInt64((ulong)((started - DateTimeOffset.UnixEpoch).Ticks / TimeSpan.TicksPerMicrosecond));
		writer.WriteUInt32((uint)part);
		writer.WriteString(previous);

		byte[] header = new byte[SshRecordingFormat.HEADER_PREFIX_LENGTH + metadata.WrittenCount + SshRecordingFormat.HASH_LENGTH];
		int magic = Encoding.ASCII.GetBytes(SshRecordingFormat.MAGIC, header);
		BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(magic), SshRecordingFormat.VERSION);
		BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(magic + sizeof(ushort)), (uint)metadata.WrittenCount);
		metadata.WrittenSpan.CopyTo(header.AsSpan(SshRecordingFormat.HEADER_PREFIX_LENGTH));
		_ = SHA256.HashData(header.AsSpan(0, header.Length - SshRecordingFormat.HASH_LENGTH), header.AsSpan(header.Length - SshRecordingFormat.HASH_LENGTH));

		return header;
	}

	/// <summary>Writes one frame into <paramref name="frame"/>, whose length is that of the frame.</summary>
	public static void Frame(Span<byte> frame, SshRecordingFrameKind kind, ulong microseconds, ReadOnlySpan<byte> payload, ReadOnlySpan<byte> previous)
	{
		BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)(SshRecordingFormat.BODY_PREFIX_LENGTH + payload.Length));
		frame[sizeof(uint)] = (byte)kind;
		BinaryPrimitives.WriteUInt64BigEndian(frame[(sizeof(uint) + sizeof(byte))..], microseconds);
		payload.CopyTo(frame[(sizeof(uint) + SshRecordingFormat.BODY_PREFIX_LENGTH)..]);
		Chain(previous, frame[..^SshRecordingFormat.HASH_LENGTH], frame[^SshRecordingFormat.HASH_LENGTH..]);
	}

	/// <summary>Computes the hash of a frame from the one before it and the frame's length and body.</summary>
	public static void Chain(ReadOnlySpan<byte> previous, ReadOnlySpan<byte> lengthAndBody, Span<byte> destination)
	{
		using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		hash.AppendData(previous);
		hash.AppendData(lengthAndBody);
		_ = hash.GetHashAndReset(destination);
	}
}
