// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// A cipher as a consumer could plug it in, with the shape of the list after ALG-75: 64 bytes of key, no IV, a length
/// encrypted on its own with the second half of the key, a 16-byte tag instead of a MAC, and a length that does not count
/// toward the alignment.
/// </summary>
internal sealed class ShapeCipher(string name) : ISshCipherAlgorithm
{
	public const int TAG = 16;

	/// <summary>Gets the key and IV lengths each instance was made with.</summary>
	public ConcurrentQueue<(bool Outbound, string Key, int IvLength)> Keys { get; } = new();

	/// <summary>Gets the sequence number of each packet.</summary>
	public ConcurrentQueue<(bool Outbound, uint SequenceNumber)> Packets { get; } = new();

	/// <summary>Gets how many bytes each request for a packet length was given.</summary>
	public ConcurrentQueue<int> Prefixes { get; } = new();

	public string Name => name;

	public int KeyLength { get; init; } = 64;

	public int IvLength => 0;

	public int BlockSize { get; init; } = 8;

	public SshCipherMacMode MacMode => SshCipherMacMode.Integrated;

	public int TagLength { get; init; } = TAG;

	public SshPacketLengthEncoding LengthEncoding { get; init; } = SshPacketLengthEncoding.EncryptedSeparately;

	public bool AlignsLengthField => false;

	public bool ExposesNextIv => false;

	public bool RequiresStrictKeyExchange { get; init; }

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		Keys.Enqueue((true, Convert.ToHexString(key), iv.Length));

		return new Transform(this, key.ToArray());
	}

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		Keys.Enqueue((false, Convert.ToHexString(key), iv.Length));

		return new Transform(this, key.ToArray());
	}

	private sealed class Transform(ShapeCipher cipher, byte[] key) : ISshPacketEncryptor, ISshPacketDecryptor
	{
		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
		{
			cipher.Packets.Enqueue((true, sequenceNumber));
			Mask(key.AsSpan(32), sequenceNumber, packet[..sizeof(uint)]);
			Mask(key.AsSpan(0, 32), sequenceNumber, packet[sizeof(uint)..]);
			Tag(sequenceNumber, packet).CopyTo(tag);
		}

		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix)
		{
			cipher.Prefixes.Enqueue(prefix.Length);
			Span<byte> length = stackalloc byte[sizeof(uint)];
			prefix[..sizeof(uint)].CopyTo(length);
			Mask(key.AsSpan(32), sequenceNumber, length);

			return BinaryPrimitives.ReadUInt32BigEndian(length);
		}

		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
		{
			cipher.Packets.Enqueue((false, sequenceNumber));

			if (!CryptographicOperations.FixedTimeEquals(Tag(sequenceNumber, packet), tag))
			{
				return false;
			}

			Mask(key.AsSpan(32), sequenceNumber, packet[..sizeof(uint)]);
			Mask(key.AsSpan(0, 32), sequenceNumber, packet[sizeof(uint)..]);

			return true;
		}

		public void Dispose()
		{
		}

		private static void Mask(ReadOnlySpan<byte> maskKey, uint sequenceNumber, Span<byte> data)
		{
			Span<byte> block = stackalloc byte[SHA256.HashSizeInBytes];
			Span<byte> input = stackalloc byte[2 * sizeof(uint)];
			BinaryPrimitives.WriteUInt32BigEndian(input, sequenceNumber);

			for (int offset = 0; offset < data.Length; offset++)
			{
				if (offset % block.Length == 0)
				{
					BinaryPrimitives.WriteInt32BigEndian(input[sizeof(uint)..], offset);
					HMACSHA256.HashData(maskKey, input, block);
				}

				data[offset] ^= block[offset % block.Length];
			}
		}

		private byte[] Tag(uint sequenceNumber, ReadOnlySpan<byte> packet)
		{
			byte[] data = new byte[sizeof(uint) + packet.Length];
			BinaryPrimitives.WriteUInt32BigEndian(data, sequenceNumber);
			packet.CopyTo(data.AsSpan(sizeof(uint)));

			return HMACSHA256.HashData(key.AsSpan(0, 32), data)[..TAG];
		}
	}
}
