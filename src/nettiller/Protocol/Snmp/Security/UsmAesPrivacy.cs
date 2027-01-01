// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>AES-CFB128 privacy (RFC 3826).</summary>
/// <remarks>
/// The feedback mode is built here over AES in ECB, as the platforms do not all offer CFB with 128-bit feedback for a short last block. It has no integrity of its own: a message is used only after its code
/// was verified. Instances are safe to use from several threads.
/// </remarks>
internal sealed class UsmAesPrivacy : IUsmPrivacy
{
	private const int KEY_LENGTH = 16;

	private const int BLOCK_LENGTH = 16;

	private const int SALT_LENGTH = 8;

	// The salt last given, which only ever goes up by one.
	private ulong _salt;

	/// <summary>Initializes the protocol with a salt counter that starts at a random value.</summary>
	public UsmAesPrivacy()
		: this(BinaryPrimitives.ReadUInt64BigEndian(RandomNumberGenerator.GetBytes(SALT_LENGTH)))
	{
	}

	/// <summary>Initializes the protocol with a given first value of the salt counter.</summary>
	public UsmAesPrivacy(ulong firstSalt) => _salt = unchecked(firstSalt - 1);

	/// <summary>Runs CFB with 128-bit feedback; the last block may be short.</summary>
	/// <exception cref="ArgumentException">The key or the initialization vector is not of 16 octets.</exception>
	[SuppressMessage("Security", "CA5358:Review cipher mode usage with cryptography experts", Justification = "ECB of one block is the primitive that CFB of RFC 3826 is built from.")]
	public static byte[] Cfb128(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> data, bool encrypt)
	{
		if (key.Length != KEY_LENGTH || iv.Length != BLOCK_LENGTH)
		{
			throw new ArgumentException("AES-128 takes a key and an initialization vector of 16 octets.");
		}

		using Aes aes = Aes.Create();
		aes.Mode = CipherMode.ECB;
		aes.Padding = PaddingMode.None;
		aes.SetKey(key);
		using ICryptoTransform block = aes.CreateEncryptor();

		byte[] register = iv.ToArray();
		byte[] stream = new byte[BLOCK_LENGTH];
		byte[] result = new byte[data.Length];
		try
		{
			for (int offset = 0; offset < data.Length; offset += BLOCK_LENGTH)
			{
				_ = block.TransformBlock(register, 0, BLOCK_LENGTH, stream, 0);
				int count = Math.Min(BLOCK_LENGTH, data.Length - offset);
				for (int i = 0; i < count; i++)
				{
					result[offset + i] = (byte)(data[offset + i] ^ stream[i]);
				}

				// The next block is fed the ciphertext, which is the output when encrypting. A short block is the last one.
				if (count == BLOCK_LENGTH)
				{
					(encrypt ? result.AsSpan(offset, count) : data.Slice(offset, count)).CopyTo(register);
				}
			}

			return result;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(stream);
		}
	}

	/// <inheritdoc/>
	public void NextSalt(int boots, Span<byte> salt) => BinaryPrimitives.WriteUInt64BigEndian(salt, Interlocked.Increment(ref _salt));

	/// <inheritdoc/>
	public byte[] Encrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> plaintext) =>
		Run(localizedKey, boots, time, salt, plaintext, encrypt: true);

	/// <inheritdoc/>
	/// <exception cref="SnmpDecodeException">The salt, which comes from the message, is not of eight octets.</exception>
	public byte[] Decrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> ciphertext) =>
		salt.Length == SALT_LENGTH
			? Run(localizedKey, boots, time, salt, ciphertext, encrypt: false)
			: throw new SnmpDecodeException("The privacy parameters are not of eight octets.", 0);

	// RFC 3826 section 3.1.2.1: the vector is the boots, the time and the salt; the key is the first 16 octets of the localized key.
	private static byte[] Run(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> data, bool encrypt)
	{
		if (salt.Length != SALT_LENGTH)
		{
			throw new ArgumentException("The salt has eight octets.", nameof(salt));
		}

		Span<byte> iv = stackalloc byte[BLOCK_LENGTH];
		BinaryPrimitives.WriteInt32BigEndian(iv, boots);
		BinaryPrimitives.WriteInt32BigEndian(iv[4..], time);
		salt.CopyTo(iv[8..]);
		return Cfb128(localizedKey[..KEY_LENGTH], iv, data, encrypt);
	}
}
