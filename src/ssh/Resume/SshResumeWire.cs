// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Resume;

/// <summary>The fields of the channel open and its confirmation, as a client writes and reads them.</summary>
/// <remarks>Specification: RFC 4251 section 5.</remarks>
internal static class SshResumeWire
{
	public const byte NEW_SESSION = 0;
	public const byte ATTACH = 1;
	public const int SECRET_LENGTH = 32;
	public const int MAXIMUM_CANDIDATES = 16;

	public static byte[] New(int replaySize)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteByte(NEW_SESSION);
		writer.WriteUInt32((uint)replaySize);

		return output.WrittenSpan.ToArray();
	}

	public static byte[] Attach(IReadOnlyList<byte[]> candidates, byte[] next, ulong read)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteByte(ATTACH);
		writer.WriteUInt32((uint)candidates.Count);

		foreach (byte[] candidate in candidates)
		{
			writer.WriteString(candidate);
		}

		writer.WriteString(next);
		writer.WriteUInt64(read);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Reads the secret of a new session, empty when the server keeps none.</summary>
	public static byte[] Secret(ReadOnlySpan<byte> confirmation)
	{
		SshDataReader reader = new(confirmation);
		byte[] secret = reader.ReadString().ToArray();

		return reader.Remaining == 0 && secret.Length is 0 or SECRET_LENGTH
			? secret
			: throw new SshException("The server confirmed the session with data that is not of one.");
	}

	/// <summary>Reads how many bytes the server has read of an attached session.</summary>
	public static ulong ServerRead(ReadOnlySpan<byte> confirmation)
	{
		SshDataReader reader = new(confirmation);
		ulong read = reader.ReadUInt64();

		return reader.Remaining == 0 ? read : throw new SshException("The server confirmed the attach with data that is not of one.");
	}
}
