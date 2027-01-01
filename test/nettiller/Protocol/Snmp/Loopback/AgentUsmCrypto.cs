// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>
/// The key localization, authentication and privacy of the agent double, written from RFC 3414, RFC 3826 and RFC 7860 with the base class library. It shares no code with the package; its CFB is the
/// mode of the library over zero-extended blocks, so that a mistake of another CFB cannot hide behind the same mistake here.
/// </summary>
[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "HMAC-SHA-1 is a protocol of RFC 3414 section 7.")]
[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "MD5 and DES are protocols of RFC 3414 sections 6 and 8.")]
internal static class AgentUsmCrypto
{
	// RFC 3414 appendix A.2: the repeated password is hashed to this length.
	private const int EXPANDED_LENGTH = 1_048_576;

	public static int MacLength(AgentAuthProtocol protocol) => protocol switch
	{
		AgentAuthProtocol.Md5 or AgentAuthProtocol.Sha1 => 12,
		AgentAuthProtocol.Sha256 => 24,
		AgentAuthProtocol.Sha384 => 32,
		AgentAuthProtocol.Sha512 => 48,
		_ => throw new ArgumentOutOfRangeException(nameof(protocol)),
	};

	/// <summary>Derives the key of a password for one engine (RFC 3414 section 2.6 and appendix A.2).</summary>
	public static byte[] Localize(AgentAuthProtocol protocol, string password, ReadOnlySpan<byte> engineId)
	{
		byte[] secret = Encoding.UTF8.GetBytes(password);
		using IncrementalHash hash = IncrementalHash.CreateHash(Name(protocol));
		byte[] block = new byte[64];
		for (int done = 0; done < EXPANDED_LENGTH; done += block.Length)
		{
			for (int i = 0; i < block.Length; i++)
			{
				block[i] = secret[(done + i) % secret.Length];
			}

			hash.AppendData(block);
		}

		byte[] userKey = hash.GetHashAndReset();
		hash.AppendData(userKey);
		hash.AppendData(engineId);
		hash.AppendData(userKey);
		return hash.GetHashAndReset();
	}

	/// <summary>Computes the authentication parameters of a message whose own are zero.</summary>
	public static byte[] Mac(AgentAuthProtocol protocol, byte[] key, byte[] message)
	{
		byte[] whole = protocol switch
		{
			AgentAuthProtocol.Md5 => HMACMD5.HashData(key, message),
			AgentAuthProtocol.Sha1 => HMACSHA1.HashData(key, message),
			AgentAuthProtocol.Sha256 => HMACSHA256.HashData(key, message),
			AgentAuthProtocol.Sha384 => HMACSHA384.HashData(key, message),
			AgentAuthProtocol.Sha512 => HMACSHA512.HashData(key, message),
			_ => throw new ArgumentOutOfRangeException(nameof(protocol)),
		};

		return whole[..MacLength(protocol)];
	}

	/// <summary>Encrypts or decrypts with AES in CFB mode with 128 bits of feedback; the output is as long as the input.</summary>
	public static byte[] Cfb(byte[] key, byte[] iv, ReadOnlySpan<byte> input, bool encrypt)
	{
		// The output of a prefix is the prefix of the output, so the zeros that fill the last block are cut off again.
		byte[] blocks = new byte[(input.Length + 15) / 16 * 16];
		input.CopyTo(blocks);
		using Aes aes = Aes.Create();
		aes.Key = key;
		byte[] output = encrypt ? aes.EncryptCfb(blocks, iv, PaddingMode.None, 128) : aes.DecryptCfb(blocks, iv, PaddingMode.None, 128);
		return output[..input.Length];
	}

	/// <summary>Encrypts or decrypts the scoped PDU of a message.</summary>
	/// <param name="protocol">The privacy protocol.</param>
	/// <param name="key">The 16 octets of the localized privacy key.</param>
	/// <param name="boots">The <c>msgAuthoritativeEngineBoots</c> of the message.</param>
	/// <param name="time">The <c>msgAuthoritativeEngineTime</c> of the message.</param>
	/// <param name="salt">The 8 octets of the <c>msgPrivacyParameters</c>.</param>
	/// <param name="input">The text; DES pads it with zeros to a multiple of 8 octets.</param>
	/// <param name="encrypt">Whether to encrypt.</param>
	public static byte[] Crypt(AgentPrivProtocol protocol, byte[] key, long boots, long time, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> input, bool encrypt)
	{
		if (protocol == AgentPrivProtocol.Aes128)
		{
			// RFC 3826 section 3.1.2.1: boots, time and salt.
			byte[] vector = new byte[16];
			BinaryPrimitives.WriteUInt32BigEndian(vector, (uint)boots);
			BinaryPrimitives.WriteUInt32BigEndian(vector.AsSpan(4), (uint)time);
			salt.CopyTo(vector.AsSpan(8));
			return Cfb(key, vector, input, encrypt);
		}

		// RFC 3414 section 8.1.1.1: the key is the first half, and the salt is combined with the second.
		byte[] iv = new byte[8];
		for (int i = 0; i < iv.Length; i++)
		{
			iv[i] = (byte)(key[8 + i] ^ salt[i]);
		}

		byte[] padded = new byte[(input.Length + 7) / 8 * 8];
		input.CopyTo(padded);
		using DES des = DES.Create();
		des.Key = key[..8];
		return encrypt ? des.EncryptCbc(padded, iv, PaddingMode.None) : des.DecryptCbc(padded, iv, PaddingMode.None);
	}

	private static HashAlgorithmName Name(AgentAuthProtocol protocol) => protocol switch
	{
		AgentAuthProtocol.Md5 => HashAlgorithmName.MD5,
		AgentAuthProtocol.Sha1 => HashAlgorithmName.SHA1,
		AgentAuthProtocol.Sha256 => HashAlgorithmName.SHA256,
		AgentAuthProtocol.Sha384 => HashAlgorithmName.SHA384,
		AgentAuthProtocol.Sha512 => HashAlgorithmName.SHA512,
		_ => throw new ArgumentOutOfRangeException(nameof(protocol)),
	};
}
