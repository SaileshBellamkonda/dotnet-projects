// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>CBC-DES privacy (RFC 3414 section 8), only when the options allow it.</summary>
/// <remarks>Instances are safe to use from several threads.</remarks>
[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "The protocol of RFC 3414 section 8 is DES, and it is off unless the options allow it.")]
internal sealed class UsmDesPrivacy : IUsmPrivacy
{
	private const int BLOCK_LENGTH = 8;

	private const int SALT_LENGTH = 8;

	// The local integer last given, which only ever goes up by one.
	private uint _salt;

	/// <summary>Initializes the protocol with a salt counter that starts at a random value.</summary>
	public UsmDesPrivacy()
		: this(BinaryPrimitives.ReadUInt32BigEndian(RandomNumberGenerator.GetBytes(sizeof(uint))))
	{
	}

	/// <summary>Initializes the protocol with a given first value of the salt counter, of which the low 32 bits count.</summary>
	public UsmDesPrivacy(ulong firstSalt) => _salt = unchecked((uint)firstSalt - 1);

	/// <inheritdoc/>
	public void NextSalt(int boots, Span<byte> salt)
	{
		BinaryPrimitives.WriteInt32BigEndian(salt, boots);
		BinaryPrimitives.WriteUInt32BigEndian(salt[sizeof(int)..], Interlocked.Increment(ref _salt));
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">The key is weak.</exception>
	public byte[] Encrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> plaintext)
	{
		if (salt.Length != SALT_LENGTH)
		{
			throw new ArgumentException("The salt has eight octets.", nameof(salt));
		}

		Span<byte> iv = stackalloc byte[BLOCK_LENGTH];
		try
		{
			MakeVector(localizedKey, salt, iv);
			using DES des = Create(localizedKey);

			// The value of the padding does not matter (RFC 3414 section 8.1.1.2).
			return des.EncryptCbc(plaintext, iv, PaddingMode.Zeros);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(iv);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="SnmpDecodeException">The salt or the ciphertext, which come from the message, have a wrong length.</exception>
	/// <exception cref="DeviceUnsupportedException">The key is weak.</exception>
	public byte[] Decrypt(ReadOnlySpan<byte> localizedKey, int boots, int time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> ciphertext)
	{
		if (salt.Length != SALT_LENGTH || ciphertext.IsEmpty || ciphertext.Length % BLOCK_LENGTH != 0)
		{
			throw new SnmpDecodeException("The privacy parameters or the ciphertext have a wrong length.", 0);
		}

		Span<byte> iv = stackalloc byte[BLOCK_LENGTH];
		try
		{
			MakeVector(localizedKey, salt, iv);
			using DES des = Create(localizedKey);
			return des.DecryptCbc(ciphertext, iv, PaddingMode.None);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(iv);
		}
	}

	// RFC 3414 section 8.1.1.1: the pre-IV is the second half of the 16-octet privacy key, and the salt is added to it bit by bit.
	private static void MakeVector(ReadOnlySpan<byte> localizedKey, ReadOnlySpan<byte> salt, Span<byte> iv)
	{
		ReadOnlySpan<byte> preVector = localizedKey.Slice(BLOCK_LENGTH, BLOCK_LENGTH);
		for (int i = 0; i < iv.Length; i++)
		{
			iv[i] = (byte)(preVector[i] ^ salt[i]);
		}
	}

	// The key is the first half of the privacy key (RFC 3414 section 8.1.1.1).
	private static DES Create(ReadOnlySpan<byte> localizedKey)
	{
		byte[] key = localizedKey[..BLOCK_LENGTH].ToArray();
		try
		{
			if (DES.IsWeakKey(key) || DES.IsSemiWeakKey(key))
			{
				throw new DeviceUnsupportedException("The SNMPv3 privacy password gives a weak DES key for this engine.");
			}

			DES des = DES.Create();
			des.Key = key;
			return des;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(key);
		}
	}
}
