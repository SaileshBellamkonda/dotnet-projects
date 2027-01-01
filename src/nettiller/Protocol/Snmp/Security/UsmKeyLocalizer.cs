// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Turns passwords into keys (RFC 3414 section 2.6 and appendix A.2, RFC 7860 section 9.3).</summary>
/// <remarks>Every key returned is a secret, which the caller clears when it is done with it.</remarks>
[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "HMAC-MD5-96 of RFC 3414 section 6 derives its key with MD5.")]
[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "HMAC-SHA-96 of RFC 3414 section 7 derives its key with SHA-1.")]
internal static class UsmKeyLocalizer
{
	// RFC 3414 appendix A.2.
	private const int EXPANDED_LENGTH = 1_048_576;

	private const int BLOCK_LENGTH = 64;

	// RFC 3414 section 11.2.
	private const int LEAST_PASSWORD_CHARACTERS = 8;

	/// <summary>Derives the user key: the hash of the password repeated to 1,048,576 octets.</summary>
	/// <exception cref="ArgumentException">The password has fewer than 8 characters.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="protocol"/> has no hash.</exception>
	public static byte[] DeriveUserKey(SnmpAuthProtocol protocol, ReadOnlySpan<byte> password)
	{
		if (Encoding.UTF8.GetCharCount(password) < LEAST_PASSWORD_CHARACTERS)
		{
			throw new ArgumentException("An SNMPv3 password has at least 8 characters.", nameof(password));
		}

		using IncrementalHash hash = IncrementalHash.CreateHash(HashName(protocol));
		Span<byte> block = stackalloc byte[BLOCK_LENGTH];
		try
		{
			int next = 0;
			for (int written = 0; written < EXPANDED_LENGTH; written += BLOCK_LENGTH)
			{
				for (int i = 0; i < block.Length; i++)
				{
					block[i] = password[next];
					next = next + 1 == password.Length ? 0 : next + 1;
				}

				hash.AppendData(block);
			}

			return hash.GetHashAndReset();
		}
		finally
		{
			CryptographicOperations.ZeroMemory(block);
		}
	}

	/// <summary>Localizes a user key to one engine.</summary>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="protocol"/> has no hash.</exception>
	public static byte[] Localize(SnmpAuthProtocol protocol, ReadOnlySpan<byte> userKey, ReadOnlySpan<byte> engineId)
	{
		using IncrementalHash hash = IncrementalHash.CreateHash(HashName(protocol));
		hash.AppendData(userKey);
		hash.AppendData(engineId);
		hash.AppendData(userKey);
		return hash.GetHashAndReset();
	}

	private static HashAlgorithmName HashName(SnmpAuthProtocol protocol) => protocol switch
	{
		SnmpAuthProtocol.Md5 => HashAlgorithmName.MD5,
		SnmpAuthProtocol.Sha1 => HashAlgorithmName.SHA1,
		SnmpAuthProtocol.Sha256 => HashAlgorithmName.SHA256,
		SnmpAuthProtocol.Sha384 => HashAlgorithmName.SHA384,
		SnmpAuthProtocol.Sha512 => HashAlgorithmName.SHA512,
		_ => throw new ArgumentOutOfRangeException(nameof(protocol)),
	};
}
