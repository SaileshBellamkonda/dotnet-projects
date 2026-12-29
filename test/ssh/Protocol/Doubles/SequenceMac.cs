// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// A MAC without a key, SHA-256 of the sequence number and the packet, so that a scripted peer can compute it and a
/// test sees which number each side used.
/// </summary>
internal sealed class SequenceMac(string name) : ISshMacAlgorithm
{
	public CryptoLog? Log { get; init; }

	public string Name => name;

	public int KeyLength => 32;

	public int TagLength => SHA256.HashSizeInBytes;

	public bool EncryptThenMac => false;

	public static byte[] Tag(uint sequenceNumber, ReadOnlySpan<byte> packet)
	{
		byte[] data = new byte[sizeof(uint) + packet.Length];
		BinaryPrimitives.WriteUInt32BigEndian(data, sequenceNumber);
		packet.CopyTo(data.AsSpan(sizeof(uint)));

		return SHA256.HashData(data);
	}

	public ISshMac Create(ReadOnlySpan<byte> key) => new Instance(name, Log);

	private sealed class Instance(string name, CryptoLog? log) : ISshMac
	{
		public void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag)
		{
			log?.Packets.Enqueue((name, true, sequenceNumber, packet[5]));
			Tag(sequenceNumber, packet).CopyTo(tag);
		}

		public bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag)
		{
			log?.Packets.Enqueue((name, false, sequenceNumber, packet[5]));

			return CryptographicOperations.FixedTimeEquals(Tag(sequenceNumber, packet), tag);
		}

		public void Dispose()
		{
		}
	}
}
