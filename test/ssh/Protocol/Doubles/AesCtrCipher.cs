// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// AES-128 in counter mode over the AES block cipher of the .NET class library, written apart from the library under
/// test (RFC 4344 section 4). Its length field is encrypted.
/// </summary>
internal sealed class AesCtrCipher : ISshCipherAlgorithm
{
	private const int BLOCK = 16;

	public string Name => "ctr@goldbull.test";

	public int KeyLength => BLOCK;

	public int IvLength => BLOCK;

	public int BlockSize => BLOCK;

	public SshCipherMacMode MacMode => SshCipherMacMode.Separate;

	public int TagLength => 0;

	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.EncryptedWithPacket;

	public bool AlignsLengthField => true;

	/// <summary>Gets a value indicating whether the reader is to treat it as it treats CBC.</summary>
	public bool ExposesNextIv { get; init; }

	public bool RequiresStrictKeyExchange => false;

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new Transform(key, iv);

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => new Transform(key, iv);

	private sealed class Transform : ISshPacketEncryptor, ISshPacketDecryptor
	{
		private readonly Aes _aes = Aes.Create();
		private readonly byte[] _counter;

		public Transform(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
		{
			_aes.Key = key.ToArray();
			_counter = iv.ToArray();
		}

		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag) => Apply(_counter, packet);

		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix)
		{
			Span<byte> block = stackalloc byte[BLOCK];
			prefix[..BLOCK].CopyTo(block);
			Apply([.. _counter], block);

			return BinaryPrimitives.ReadUInt32BigEndian(block);
		}

		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
		{
			Apply(_counter, packet);

			return true;
		}

		public void Dispose() => _aes.Dispose();

		[SuppressMessage("Security", "CA5358:Review cipher mode usage with cryptography experts", Justification = "Counter mode encrypts one counter block at a time.")]
		private void Apply(byte[] counter, Span<byte> data)
		{
			Span<byte> keyStream = stackalloc byte[BLOCK];

			for (int offset = 0; offset < data.Length; offset += BLOCK)
			{
				_aes.EncryptEcb(counter, keyStream, PaddingMode.None);

				for (int index = 0; index < BLOCK && offset + index < data.Length; index++)
				{
					data[offset + index] ^= keyStream[index];
				}

				for (int index = BLOCK - 1; index >= 0 && ++counter[index] == 0; index--)
				{
				}
			}
		}
	}
}
