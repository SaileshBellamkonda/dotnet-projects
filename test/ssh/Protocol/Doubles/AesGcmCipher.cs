// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// AES-128-GCM of the .NET class library with the packet layout of RFC 5647 section 7: the length field is clear and
/// authenticated, and the last eight nonce bytes count the packets.
/// </summary>
internal sealed class AesGcmCipher : ISshCipherAlgorithm
{
	private const int TAG = 16;

	public string Name => "gcm@goldbull.test";

	public int KeyLength => 16;

	public int IvLength => 12;

	public int BlockSize => 16;

	public SshCipherMacMode MacMode => SshCipherMacMode.Integrated;

	public int TagLength => TAG;

	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.Clear;

	public bool AlignsLengthField => false;

	public bool ExposesNextIv => false;

	public bool RequiresStrictKeyExchange => false;

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new Transform(key, iv);

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new Transform(key, iv);

	private sealed class Transform(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) : ISshPacketEncryptor, ISshPacketDecryptor
	{
		private readonly AesGcm _gcm = new(key, TAG);
		private readonly byte[] _nonce = iv.ToArray();

		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
		{
			_gcm.Encrypt(_nonce, packet[4..], packet[4..], tag, packet[..4]);
			Count();
		}

		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix) => BinaryPrimitives.ReadUInt32BigEndian(prefix);

		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
		{
			try
			{
				_gcm.Decrypt(_nonce, packet[4..], tag, packet[4..], packet[..4]);
			}
			catch (AuthenticationTagMismatchException)
			{
				return false;
			}

			Count();

			return true;
		}

		public void Dispose() => _gcm.Dispose();

		private void Count() =>
			BinaryPrimitives.WriteUInt64BigEndian(_nonce.AsSpan(4), BinaryPrimitives.ReadUInt64BigEndian(_nonce.AsSpan(4)) + 1);
	}
}
