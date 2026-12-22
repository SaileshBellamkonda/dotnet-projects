// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>HMAC-SHA-256 of the .NET class library over the sequence number and the packet (RFC 4253 section 6.4).</summary>
internal sealed class HmacSha256Mac : ISshMacAlgorithm
{
	public string Name => "mac@goldbull.test";

	public int KeyLength => HMACSHA256.HashSizeInBytes;

	public int TagLength => HMACSHA256.HashSizeInBytes;

	public bool EncryptThenMac => false;

	public ISshMac Create(ReadOnlySpan<byte> key) => new Instance(key.ToArray());

	private sealed class Instance(byte[] key) : ISshMac
	{
		public void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag)
		{
			byte[] data = new byte[sizeof(uint) + packet.Length];
			BinaryPrimitives.WriteUInt32BigEndian(data, sequenceNumber);
			packet.CopyTo(data.AsSpan(sizeof(uint)));
			HMACSHA256.HashData(key, data, tag);
		}

		public bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag)
		{
			Span<byte> expected = stackalloc byte[HMACSHA256.HashSizeInBytes];
			Compute(sequenceNumber, packet, expected);

			return CryptographicOperations.FixedTimeEquals(expected, tag);
		}

		public void Dispose()
		{
		}
	}
}
