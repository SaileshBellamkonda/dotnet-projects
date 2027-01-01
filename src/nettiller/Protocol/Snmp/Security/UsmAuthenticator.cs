// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>The message authentication codes of the model (RFC 3414 sections 6.3 and 7.3, RFC 7860 section 4).</summary>
/// <remarks>The keys are localized keys.</remarks>
internal static class UsmAuthenticator
{
	/// <summary>Gives the octets of the code of a protocol.</summary>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="protocol"/> has no code.</exception>
	public static int MacLength(SnmpAuthProtocol protocol) => protocol switch
	{
		SnmpAuthProtocol.Md5 or SnmpAuthProtocol.Sha1 => 12,
		SnmpAuthProtocol.Sha256 => 24,
		SnmpAuthProtocol.Sha384 => 32,
		SnmpAuthProtocol.Sha512 => 48,
		_ => throw new ArgumentOutOfRangeException(nameof(protocol)),
	};

	/// <summary>Computes the truncated code over the data.</summary>
	/// <exception cref="ArgumentException"><paramref name="mac"/> is not of the length of the protocol.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="protocol"/> has no code.</exception>
	[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "HMAC-MD5-96 is a protocol of RFC 3414 section 6.")]
	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "HMAC-SHA-96 is a protocol of RFC 3414 section 7.")]
	public static void Compute(SnmpAuthProtocol protocol, ReadOnlySpan<byte> key, ReadOnlySpan<byte> data, Span<byte> mac)
	{
		if (mac.Length != MacLength(protocol))
		{
			throw new ArgumentException("The code has another length than that of the protocol.", nameof(mac));
		}

		// The one-shot methods follow the policy of the platform, which an incremental hash does not.
		Span<byte> whole = stackalloc byte[HMACSHA512.HashSizeInBytes];
		_ = protocol switch
		{
			SnmpAuthProtocol.Md5 => HMACMD5.HashData(key, data, whole),
			SnmpAuthProtocol.Sha1 => HMACSHA1.HashData(key, data, whole),
			SnmpAuthProtocol.Sha256 => HMACSHA256.HashData(key, data, whole),
			SnmpAuthProtocol.Sha384 => HMACSHA384.HashData(key, data, whole),
			_ => HMACSHA512.HashData(key, data, whole),
		};
		whole[..mac.Length].CopyTo(mac);
		CryptographicOperations.ZeroMemory(whole);
	}

	/// <summary>Puts the code of a message, computed with its field zeroed, into that field.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The field is not inside the message, or <paramref name="protocol"/> has no code.</exception>
	public static void Sign(SnmpAuthProtocol protocol, ReadOnlySpan<byte> key, Span<byte> message, int macOffset)
	{
		Span<byte> field = message.Slice(macOffset, MacLength(protocol));
		field.Clear();

		// The code goes to a buffer of its own first, as the field is part of what it is computed over.
		Span<byte> mac = stackalloc byte[field.Length];
		Compute(protocol, key, message, mac);
		mac.CopyTo(field);
	}

	/// <summary>Checks the code of a received message, over the octets as they arrived, in constant time.</summary>
	/// <returns><see langword="false"/> also when the field has another length than that of the protocol or is not inside the message.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="protocol"/> has no code.</exception>
	public static bool Verify(SnmpAuthProtocol protocol, ReadOnlySpan<byte> key, ReadOnlySpan<byte> message, int macOffset, int macLength)
	{
		int length = MacLength(protocol);
		if (macLength != length || macOffset < 0 || macOffset > message.Length - length)
		{
			return false;
		}

		byte[] rented = ArrayPool<byte>.Shared.Rent(message.Length);
		try
		{
			Span<byte> copy = rented.AsSpan(0, message.Length);
			message.CopyTo(copy);
			copy.Slice(macOffset, length).Clear();

			Span<byte> expected = stackalloc byte[length];
			Compute(protocol, key, copy, expected);
			bool matches = CryptographicOperations.FixedTimeEquals(expected, message.Slice(macOffset, length));
			CryptographicOperations.ZeroMemory(expected);
			return matches;
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(rented, clearArray: true);
		}
	}
}
