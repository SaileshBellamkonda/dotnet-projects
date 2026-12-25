// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>The wire forms of <c>ssh-dss</c> keys and signatures, and which of them are taken.</summary>
/// <remarks>
/// <para>
/// A key has a prime of 1024 to 3072 bits and a subgroup of 160 bits, which is what a signature with two 160-bit
/// numbers needs.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.6; RFC 9987 section 5.2; NIST SP 800-89 section 5.3.1.
/// </para>
/// </remarks>
internal static class SshDsaEncoding
{
	/// <summary>The length of the subgroup order, and of each number of a signature.</summary>
	public const int SUBGROUP_LENGTH = 20;

	/// <summary>The longest prime, in bytes.</summary>
	public const int MAXIMUM_PRIME_LENGTH = 3072 / 8;

	private const int MINIMUM_BITS = 1024;

	/// <summary>Reads a public key blob that is taken.</summary>
	public static bool TryRead(ReadOnlySpan<byte> blob, out DSAParameters parameters)
	{
		parameters = default;

		try
		{
			SshDataReader reader = new(blob);

			if (reader.ReadName() != SshLegacyAlgorithmNames.SSH_DSS)
			{
				return false;
			}

			ReadOnlySpan<byte> p = Positive(ref reader);
			ReadOnlySpan<byte> q = Positive(ref reader);
			ReadOnlySpan<byte> g = Positive(ref reader);
			ReadOnlySpan<byte> y = Positive(ref reader);

			if (reader.Remaining != 0 || !IsUsable(p, q, g, y))
			{
				return false;
			}

			parameters = Public(p, q, g, y);

			return true;
		}
		catch (SshException)
		{
			return false;
		}
	}

	/// <summary>Says whether the four public numbers, without leading zeros, make a key that is taken.</summary>
	public static bool IsUsable(ReadOnlySpan<byte> p, ReadOnlySpan<byte> q, ReadOnlySpan<byte> g, ReadOnlySpan<byte> y)
	{
		// The sizes are judged before any arithmetic on the numbers.
		if (p.Length > MAXIMUM_PRIME_LENGTH || q.Length != SUBGROUP_LENGTH || (q[0] & 0x80) == 0 || g.Length > p.Length || y.Length > p.Length)
		{
			return false;
		}

		BigInteger prime = new(p, isUnsigned: true, isBigEndian: true);
		BigInteger generator = new(g, isUnsigned: true, isBigEndian: true);
		BigInteger value = new(y, isUnsigned: true, isBigEndian: true);

		if (prime.GetBitLength() < MINIMUM_BITS || prime.IsEven || (q[^1] & 1) != 1
			|| generator <= BigInteger.One || generator >= prime || value <= BigInteger.One || value >= prime)
		{
			return false;
		}

		// Both belong to the subgroup of order q (NIST SP 800-89 section 5.3.1), so neither has a small order.
		BigInteger order = new(q, isUnsigned: true, isBigEndian: true);

		return BigInteger.ModPow(generator, order, prime).IsOne && BigInteger.ModPow(value, order, prime).IsOne;
	}

	/// <summary>Gets the public numbers in the lengths .NET takes them in.</summary>
	public static DSAParameters Public(ReadOnlySpan<byte> p, ReadOnlySpan<byte> q, ReadOnlySpan<byte> g, ReadOnlySpan<byte> y) => new()
	{
		P = p.ToArray(),
		Q = q.ToArray(),
		G = Padded(g, p.Length),
		Y = Padded(y, p.Length),
	};

	/// <summary>Gets a number in a given length, with zeros in front.</summary>
	public static byte[] Padded(ReadOnlySpan<byte> number, int length)
	{
		byte[] padded = new byte[length];
		number.CopyTo(padded.AsSpan(length - number.Length));

		return padded;
	}

	/// <summary>Reads an <c>mpint</c> that is positive, without its leading zero.</summary>
	/// <exception cref="SshException">Thrown when there is none.</exception>
	public static ReadOnlySpan<byte> Positive(ref SshDataReader reader)
	{
		ReadOnlySpan<byte> number = reader.ReadString();

		if (number.IsEmpty || (number[0] & 0x80) != 0)
		{
			throw new SshException("A number of the key is not positive.");
		}

		number = number.TrimStart((byte)0);

		return number.IsEmpty ? throw new SshException("A number of the key is zero.") : number;
	}

	/// <summary>Writes a positive number as an <c>mpint</c>.</summary>
	public static void WritePositive(ref SshDataWriter writer, ReadOnlySpan<byte> number)
	{
		number = number.TrimStart((byte)0);
		byte[] value = Padded(number, number.Length + (number.Length > 0 && (number[0] & 0x80) != 0 ? 1 : 0));
		writer.WriteString(value);
		CryptographicOperations.ZeroMemory(value);
	}

	/// <summary>Gets the public key of the parameters.</summary>
	public static SshPublicKey PublicKey(DSAParameters parameters)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(SshLegacyAlgorithmNames.SSH_DSS);
		WritePositive(ref writer, parameters.P);
		WritePositive(ref writer, parameters.Q);
		WritePositive(ref writer, parameters.G);
		WritePositive(ref writer, parameters.Y);

		return new SshPublicKey { KeyType = SshLegacyAlgorithmNames.SSH_DSS, Blob = buffer.WrittenSpan.ToArray() };
	}
}
