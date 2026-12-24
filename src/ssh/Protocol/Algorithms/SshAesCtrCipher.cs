// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The AES ciphers in counter mode.</summary>
/// <remarks>
/// <para>
/// The length field is encrypted with the packet, and the cipher does not authenticate: a MAC is negotiated beside it.
/// </para>
/// <para>
/// Specification: RFC 4344 section 4.
/// </para>
/// </remarks>
public sealed class SshAesCtrCipher : ISshCipherAlgorithm
{
	private const int BLOCK = 16;

	private SshAesCtrCipher(string name, int keyLength)
	{
		Name = name;
		KeyLength = keyLength;
	}

	/// <summary>Gets <c>aes128-ctr</c>.</summary>
	/// <value>A 16-byte key.</value>
	public static SshAesCtrCipher Aes128 { get; } = new(SshCipherNames.AES128_CTR, 16);

	/// <summary>Gets <c>aes192-ctr</c>.</summary>
	/// <value>A 24-byte key.</value>
	public static SshAesCtrCipher Aes192 { get; } = new(SshCipherNames.AES192_CTR, 24);

	/// <summary>Gets <c>aes256-ctr</c>.</summary>
	/// <value>A 32-byte key.</value>
	public static SshAesCtrCipher Aes256 { get; } = new(SshCipherNames.AES256_CTR, 32);

	/// <inheritdoc />
	public string Name { get; }

	/// <inheritdoc />
	public int KeyLength { get; }

	/// <inheritdoc />
	public int IvLength => BLOCK;

	/// <inheritdoc />
	public int BlockSize => BLOCK;

	/// <inheritdoc />
	public SshCipherMacMode MacMode => SshCipherMacMode.Separate;

	/// <inheritdoc />
	public int TagLength => 0;

	/// <inheritdoc />
	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.EncryptedWithPacket;

	/// <inheritdoc />
	public bool AlignsLengthField => true;

	/// <inheritdoc />
	public bool ExposesNextIv => false;

	/// <inheritdoc />
	public bool RequiresStrictKeyExchange => false;

	/// <inheritdoc />
	/// <exception cref="ArgumentException">Thrown when the key or the IV has another length than the cipher's.</exception>
	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => Create(key, iv);

	/// <inheritdoc />
	/// <exception cref="ArgumentException">Thrown when the key or the IV has another length than the cipher's.</exception>
	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => Create(key, iv);

	private Direction Create(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		if (key.Length != KeyLength)
		{
			throw new ArgumentException($"The key of {Name} has {KeyLength} bytes.", nameof(key));
		}

		if (iv.Length != BLOCK)
		{
			throw new ArgumentException($"The IV of {Name} has {BLOCK} bytes.", nameof(iv));
		}

		return new Direction(key, iv);
	}

	// One direction under one key. The counter starts at the IV, goes up by one for each block modulo 2^128, carries on
	// from packet to packet and is never sent (RFC 4344 section 4).
	[SuppressMessage("Security", "CA5358:Review cipher mode usage with cryptography experts", Justification = "Counter mode encrypts counter blocks, never the data, with AES in ECB.")]
	// Gap ALG-G4.
	private sealed class Direction : ISshPacketEncryptor, ISshPacketDecryptor
	{
		// The counter blocks of one call into AES, so that a packet does not cost a call for each of its blocks.
		private const int BATCH = 64 * BLOCK;

		private readonly Aes _aes = Aes.Create();
		private UInt128 _counter;

		public Direction(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
		{
			_aes.SetKey(key);
			_counter = BinaryPrimitives.ReadUInt128BigEndian(iv);
		}

		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag) => Apply(packet);

		// The counter stays where it is: the block is decrypted again with the rest of the packet.
		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix)
		{
			Span<byte> block = stackalloc byte[BLOCK];
			UInt128 before = _counter;

			prefix[..BLOCK].CopyTo(block);
			Apply(block);
			_counter = before;

			uint length = BinaryPrimitives.ReadUInt32BigEndian(block);
			CryptographicOperations.ZeroMemory(block);

			return length;
		}

		// Counter mode authenticates nothing; the MAC beside it does.
		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
		{
			Apply(packet);

			return true;
		}

		public void Dispose()
		{
			_aes.Dispose();
			_counter = default;
		}

		private static void Xor(Span<byte> data, ReadOnlySpan<byte> keyStream)
		{
			int index = 0;

			for (; index <= data.Length - Vector<byte>.Count; index += Vector<byte>.Count)
			{
				(new Vector<byte>(data[index..]) ^ new Vector<byte>(keyStream[index..])).CopyTo(data[index..]);
			}

			for (; index < data.Length; index++)
			{
				data[index] ^= keyStream[index];
			}
		}

		// A call moves the counter past a block it used only part of. That is safe here only because the packet writer pads
		// to whole blocks and the packet reader refuses a length that is not aligned, so every call ends on a block.
		private void Apply(Span<byte> data)
		{
			Span<byte> counters = stackalloc byte[BATCH];
			Span<byte> keyStream = stackalloc byte[BATCH];

			while (!data.IsEmpty)
			{
				int length = Math.Min(data.Length, BATCH);
				int blocks = (length + BLOCK - 1) / BLOCK;

				for (int block = 0; block < blocks; block++)
				{
					BinaryPrimitives.WriteUInt128BigEndian(counters[(block * BLOCK)..], _counter);
					_counter = unchecked(_counter + 1);
				}

				_aes.EncryptEcb(counters[..(blocks * BLOCK)], keyStream, PaddingMode.None);
				Xor(data[..length], keyStream);
				data = data[length..];
			}

			CryptographicOperations.ZeroMemory(keyStream);
		}
	}
}
