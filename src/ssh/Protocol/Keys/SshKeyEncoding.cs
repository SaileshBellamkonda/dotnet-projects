// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The public key blobs and signature blobs of RSA and ECDSA keys.</summary>
/// <remarks>
/// Specification: RFC 4253 section 6.6; RFC 5656 sections 3.1 and 3.1.2; RFC 8017 section 3.1 for the numbers of an RSA
/// key. The accepted RSA sizes are a GoldBull design choice.
/// </remarks>
internal static class SshKeyEncoding
{
	public const string RSA_KEY_TYPE = "ssh-rsa";

	private const int MINIMUM_RSA_BITS = 2048;
	private const int MAXIMUM_RSA_BITS = 16384;
	private const byte UNCOMPRESSED_POINT = 4;

	/// <summary>Reads an <c>ssh-rsa</c> blob; the sizes are judged before any RSA operation.</summary>
	public static bool TryReadRsa(ReadOnlySpan<byte> blob, out RSAParameters parameters, int minimumBits = MINIMUM_RSA_BITS)
	{
		parameters = default;

		try
		{
			SshDataReader reader = new(blob);

			if (reader.ReadName() != RSA_KEY_TYPE)
			{
				return false;
			}

			BigInteger exponent = reader.ReadMpint();
			BigInteger modulus = reader.ReadMpint();

			if (reader.Remaining != 0 || exponent < 3 || exponent.IsEven || modulus <= exponent || modulus.IsEven
				|| modulus.GetBitLength() < minimumBits || modulus.GetBitLength() > MAXIMUM_RSA_BITS)
			{
				return false;
			}

			parameters = new RSAParameters
			{
				Exponent = exponent.ToByteArray(isUnsigned: true, isBigEndian: true),
				Modulus = modulus.ToByteArray(isUnsigned: true, isBigEndian: true),
			};

			return true;
		}
		catch (SshException)
		{
			return false;
		}
	}

	/// <summary>Reads an ECDSA blob of one curve. Whether the point is on the curve shows when it is imported.</summary>
	public static bool TryReadEcdsa(ReadOnlySpan<byte> blob, SshNistCurve curve, out ECParameters parameters)
	{
		parameters = default;

		try
		{
			SshDataReader reader = new(blob);

			if (reader.ReadName() != curve.AlgorithmName || reader.ReadName() != curve.Identifier)
			{
				return false;
			}

			ReadOnlySpan<byte> point = reader.ReadString();
			int length = curve.FieldLength;

			// Checked here and not left to the import: platforms do not refuse the same points, nor in the same way.
			if (reader.Remaining != 0 || point.Length != 1 + (2 * length) || point[0] != UNCOMPRESSED_POINT
				|| !curve.Holds(point.Slice(1, length), point[(1 + length)..]))
			{
				return false;
			}

			parameters = new ECParameters
			{
				Curve = curve.Curve,
				Q = new ECPoint { X = point.Slice(1, length).ToArray(), Y = point[(1 + length)..].ToArray() },
			};

			return true;
		}
		catch (SshException)
		{
			return false;
		}
	}

	public static SshPublicKey Rsa(RSAParameters parameters)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(RSA_KEY_TYPE);
		writer.WriteMpint(new BigInteger(parameters.Exponent, isUnsigned: true, isBigEndian: true));
		writer.WriteMpint(new BigInteger(parameters.Modulus, isUnsigned: true, isBigEndian: true));

		return new SshPublicKey { KeyType = RSA_KEY_TYPE, Blob = buffer.WrittenSpan.ToArray() };
	}

	public static SshPublicKey Ecdsa(SshNistCurve curve, ECPoint q)
	{
		byte[] point = [UNCOMPRESSED_POINT, .. q.X!, .. q.Y!];
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(curve.AlgorithmName);
		writer.WriteString(curve.Identifier);
		writer.WriteString(point);

		return new SshPublicKey { KeyType = curve.AlgorithmName, Blob = buffer.WrittenSpan.ToArray() };
	}

	/// <summary>
	/// Makes a public key from a blob, named by its first string, or <see langword="null"/> when it has no such name.
	/// Whether the rest is a key of that type is for the key type to say.
	/// </summary>
	public static SshPublicKey? ReadPublicKey(ReadOnlyMemory<byte> blob)
	{
		try
		{
			SshDataReader reader = new(blob.Span);

			return new SshPublicKey { KeyType = reader.ReadName(), Blob = blob };
		}
		catch (SshException)
		{
			return null;
		}
	}

	/// <summary>Makes a signature blob: the algorithm name and the signature as a string.</summary>
	public static ReadOnlyMemory<byte> Signature(string algorithm, ReadOnlySpan<byte> value)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(algorithm);
		writer.WriteString(value);

		return buffer.WrittenMemory;
	}
}
