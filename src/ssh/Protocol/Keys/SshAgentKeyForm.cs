// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>
/// The fields of a private key as the agent protocol carries them after the key type name. The numbers are taken as
/// bytes, so that the secret ones can be zeroed.
/// </summary>
/// <remarks>Specification: RFC 9987 sections 5.2.2 and 5.2.4; RFC 4251 section 5.</remarks>
internal static class SshAgentKeyForm
{
	private const int MAXIMUM_RSA_BYTES = 16384 / 8;

	/// <summary>Reads <c>n, e, d, iqmp, p, q</c>.</summary>
	/// <exception cref="SshKeyException">Thrown when the fields are damaged or the key is of a size that is not used.</exception>
	public static RSAParameters ReadRsa(ReadOnlySpan<byte> data, out int bytesRead)
	{
		try
		{
			SshDataReader reader = new(data);
			ReadOnlySpan<byte> modulus = Positive(ref reader);
			ReadOnlySpan<byte> exponent = Positive(ref reader);
			ReadOnlySpan<byte> privateExponent = Positive(ref reader);
			ReadOnlySpan<byte> inverse = Positive(ref reader);
			ReadOnlySpan<byte> p = Positive(ref reader);
			ReadOnlySpan<byte> q = Positive(ref reader);
			bytesRead = data.Length - reader.Remaining;

			// The size is judged before any arithmetic on the numbers.
			int half = (modulus.Length + 1) / 2;

			if (modulus.Length > MAXIMUM_RSA_BYTES || privateExponent.Length > modulus.Length || p.Length > half || q.Length > half
				|| inverse.Length > half)
			{
				throw new SshKeyException("The RSA key has sizes that are not used.") { Failure = SshKeyFailure.Unsupported };
			}

			if (p is [1] || q is [1])
			{
				throw Malformed("A prime of the RSA key is one.");
			}

			return new RSAParameters
			{
				Modulus = modulus.ToArray(),
				Exponent = exponent.ToArray(),
				D = Padded(privateExponent, modulus.Length),
				InverseQ = Padded(inverse, half),
				P = Padded(p, half),
				Q = Padded(q, half),
				DP = Reduced(privateExponent, p, half),
				DQ = Reduced(privateExponent, q, half),
			};
		}
		catch (SshException exception) when (exception is not SshKeyException)
		{
			throw Malformed("The agent form of the key is damaged.", exception);
		}
	}

	/// <summary>Reads the curve name, <c>Q</c> and <c>d</c>.</summary>
	/// <exception cref="SshKeyException">Thrown when the fields are damaged or name another curve.</exception>
	public static ECParameters ReadEcdsa(ReadOnlySpan<byte> data, SshNistCurve curve, out int bytesRead)
	{
		try
		{
			SshDataReader reader = new(data);

			if (reader.ReadName() != curve.Identifier)
			{
				throw Malformed("The agent form names another curve.");
			}

			ReadOnlySpan<byte> point = reader.ReadString();
			ReadOnlySpan<byte> scalar = Positive(ref reader);
			bytesRead = data.Length - reader.Remaining;
			int length = curve.FieldLength;

			return point.Length == 1 + (2 * length) && point[0] == 4 && scalar.Length <= length
				&& curve.Holds(point.Slice(1, length), point[(1 + length)..])
				? new ECParameters
				{
					Curve = curve.Curve,
					D = Padded(scalar, length),
					Q = new ECPoint { X = point.Slice(1, length).ToArray(), Y = point[(1 + length)..].ToArray() },
				}
				: throw Malformed("The agent form holds no key of the curve.");
		}
		catch (SshException exception) when (exception is not SshKeyException)
		{
			throw Malformed("The agent form of the key is damaged.", exception);
		}
	}

	/// <summary>Writes <c>n, e, d, iqmp, p, q</c>.</summary>
	public static byte[] WriteRsa(RSAParameters parameters)
	{
		// Room for everything at once, so that no buffer with a part of the key is left behind by growth.
		ArrayBufferWriter<byte> buffer = new(8 * (parameters.Modulus!.Length + 8));
		SshDataWriter writer = new(buffer);

		foreach (byte[] number in (byte[][])[parameters.Modulus, parameters.Exponent!, parameters.D!, parameters.InverseQ!, parameters.P!, parameters.Q!])
		{
			WritePositive(ref writer, number);
		}

		return Take(buffer);
	}

	/// <summary>Writes the curve name, <c>Q</c> and <c>d</c>.</summary>
	public static byte[] WriteEcdsa(SshNistCurve curve, ECParameters parameters)
	{
		ArrayBufferWriter<byte> buffer = new(8 * (curve.FieldLength + 8));
		SshDataWriter writer = new(buffer);
		writer.WriteString(curve.Identifier);
		writer.WriteString((byte[])[4, .. parameters.Q.X!, .. parameters.Q.Y!]);
		WritePositive(ref writer, parameters.D!);

		return Take(buffer);
	}

	private static byte[] Take(ArrayBufferWriter<byte> buffer)
	{
		byte[] result = buffer.WrittenSpan.ToArray();

		// Zeroes what was written.
		buffer.Clear();

		return result;
	}

	// An mpint that has to be above zero, without its sign byte (RFC 4251 section 5).
	private static ReadOnlySpan<byte> Positive(ref SshDataReader reader)
	{
		ReadOnlySpan<byte> value = reader.ReadString();

		if (value.IsEmpty || value[0] >= 0x80 || (value[0] == 0 && (value.Length == 1 || value[1] < 0x80)))
		{
			throw Malformed("A number of the key is not a positive mpint in its shortest form.");
		}

		return value[0] == 0 ? value[1..] : value;
	}

	private static void WritePositive(ref SshDataWriter writer, ReadOnlySpan<byte> magnitude)
	{
		ReadOnlySpan<byte> value = magnitude.TrimStart((byte)0);
		bool sign = !value.IsEmpty && value[0] >= 0x80;
		byte[] encoded = new byte[value.Length + (sign ? 1 : 0)];
		value.CopyTo(encoded.AsSpan(sign ? 1 : 0));
		writer.WriteString(encoded);
		CryptographicOperations.ZeroMemory(encoded);
	}

	private static byte[] Padded(ReadOnlySpan<byte> value, int length)
	{
		byte[] result = new byte[length];
		value.CopyTo(result.AsSpan(length - value.Length));

		return result;
	}

	/// <summary>Computes <c>d mod (prime - 1)</c>.</summary>
	/// <remarks>
	/// The arithmetic is done with <see cref="System.Numerics.BigInteger"/>. Its copies of the private exponent and the
	/// primes cannot be erased and stay in memory until it is reused.
	/// </remarks>
	private static byte[] Reduced(ReadOnlySpan<byte> exponent, ReadOnlySpan<byte> prime, int length)
	{
		BigInteger remainder = new BigInteger(exponent, isUnsigned: true, isBigEndian: true)
			% (new BigInteger(prime, isUnsigned: true, isBigEndian: true) - BigInteger.One);

		return Padded(remainder.ToByteArray(isUnsigned: true, isBigEndian: true), length);
	}

	private static SshKeyException Malformed(string message, Exception? inner = null) => new(message, inner) { Failure = SshKeyFailure.Malformed };
}
