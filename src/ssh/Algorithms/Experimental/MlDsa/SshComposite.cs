// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>The construction of <c>ssh-mldsa87-p384</c>: its wire forms and the bytes both keys sign.</summary>
/// <remarks>
/// <para>
/// The public value is the ML-DSA-87 key and then <c>string Q</c>. The signature value is the ML-DSA-87 signature and
/// then <c>mpint r</c> and <c>mpint s</c>.
/// </para>
/// <para>
/// ECDSA signs with SHA-384, which the LAMPS draft sets for this pair; the SSH draft names no hash. The SSH draft states
/// no checks of the numbers either, so what is read is strict: an uncompressed point on the curve, positive mpints in
/// their shortest form of at most 48 bytes, and no byte after them.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-composite-sigs-01 sections 4.1 and 4.2; draft-ietf-lamps-pq-composite-sigs-19 section 6.
/// </para>
/// </remarks>
internal static class SshComposite
{
	// Gap EXP-G8.
	public const string NAME = SshExperimentalAlgorithmNames.SSH_MLDSA87_P384;

	// Gap EXP-G9.
	public const int FIELD_LENGTH = 48;

	// An uncompressed point: 0x04, x and y.
	private const int POINT_LENGTH = 1 + (2 * FIELD_LENGTH);

	private static readonly int _mlDsaKeyLength = MLDsaAlgorithm.MLDsa87.PublicKeySizeInBytes;

	private static readonly int _mlDsaSignatureLength = MLDsaAlgorithm.MLDsa87.SignatureSizeInBytes;

	// The context of the ML-DSA signature, and part of what both keys sign.
	public static ReadOnlySpan<byte> Label => "COMPSIG-MLDSA87-ECDSA-P384-SHA512"u8;

	/// <summary>Makes <c>M'</c>: a fixed prefix, the label, an empty context and SHA-512 of the message.</summary>
	public static byte[] Message(ReadOnlySpan<byte> data) =>
		[.. "CompositeAlgorithmSignatures2025"u8, .. Label, 0, .. SHA512.HashData(data)];

	public static SshPublicKey PublicKey(ReadOnlySpan<byte> mlDsaKey, ECPoint point)
	{
		ArrayBufferWriter<byte> value = new(mlDsaKey.Length + sizeof(uint) + POINT_LENGTH);
		value.Write(mlDsaKey);
		SshDataWriter writer = new(value);
		writer.WriteString((byte[])[4, .. point.X!, .. point.Y!]);

		return SshPostQuantumEncoding.PublicKey(NAME, value.WrittenSpan);
	}

	/// <summary>Reads a public key blob. Whether the point is on the curve is judged by the import of what is returned.</summary>
	public static bool TryReadPublicKey(ReadOnlySpan<byte> blob, out ReadOnlySpan<byte> mlDsaKey, out ECParameters ecdsaKey)
	{
		mlDsaKey = default;
		ecdsaKey = default;

		if (!SshPostQuantumEncoding.TryRead(blob, NAME, out ReadOnlySpan<byte> value)
			|| value.Length != _mlDsaKeyLength + sizeof(uint) + POINT_LENGTH)
		{
			return false;
		}

		try
		{
			SshDataReader reader = new(value[_mlDsaKeyLength..]);
			ReadOnlySpan<byte> point = reader.ReadString();

			if (reader.Remaining != 0 || point.Length != POINT_LENGTH || point[0] != 4 || !IsOnTheCurve(point))
			{
				return false;
			}

			mlDsaKey = value[.._mlDsaKeyLength];
			ecdsaKey = new ECParameters
			{
				Curve = ECCurve.NamedCurves.nistP384,
				Q = new ECPoint { X = point.Slice(1, FIELD_LENGTH).ToArray(), Y = point[(1 + FIELD_LENGTH)..].ToArray() },
			};

			return true;
		}
		catch (SshException)
		{
			return false;
		}
	}

	// Windows takes a private value of another key, so a signature is made with it and checked with the public point.
	public static void DemandPair(ECDsa key, ECParameters claimed)
	{
		byte[] message = "key pair check"u8.ToArray();
		byte[] signature = key.SignData(message, HashAlgorithmName.SHA384);
		using ECDsa publicKey = ECDsa.Create(new ECParameters { Curve = claimed.Curve, Q = claimed.Q });

		if (!publicKey.VerifyData(message, signature, HashAlgorithmName.SHA384))
		{
			throw new CryptographicException("The private value does not belong to the public key.");
		}
	}

	// The key type of the curve checks the point the same way on every platform.
	private static bool IsOnTheCurve(ReadOnlySpan<byte> point)
	{
		ArrayBufferWriter<byte> blob = new();
		SshDataWriter writer = new(blob);
		writer.WriteString(SshEcdsaKeyType.NistP384.Name);
		writer.WriteString("nistp384");
		writer.WriteString(point);

		return SshEcdsaKeyType.NistP384.IsValidPublicKey(blob.WrittenSpan);
	}

	/// <summary>Makes the signature value from the ML-DSA signature and the fixed width <c>r</c> and <c>s</c>.</summary>
	public static byte[] SignatureValue(ReadOnlySpan<byte> mlDsaSignature, ReadOnlySpan<byte> ecdsaSignature)
	{
		ArrayBufferWriter<byte> value = new();
		value.Write(mlDsaSignature);
		SshDataWriter writer = new(value);
		writer.WriteMpint(new BigInteger(ecdsaSignature[..FIELD_LENGTH], isUnsigned: true, isBigEndian: true));
		writer.WriteMpint(new BigInteger(ecdsaSignature[FIELD_LENGTH..], isUnsigned: true, isBigEndian: true));

		return value.WrittenSpan.ToArray();
	}

	/// <summary>
	/// Splits a signature value into the ML-DSA signature and the fixed width <c>r</c> and <c>s</c>. Both numbers are
	/// positive mpints in their shortest form, and nothing follows them.
	/// </summary>
	public static bool TryReadSignature(ReadOnlySpan<byte> value, out ReadOnlySpan<byte> mlDsaSignature, Span<byte> ecdsaSignature)
	{
		mlDsaSignature = default;

		if (value.Length <= _mlDsaSignatureLength)
		{
			return false;
		}

		try
		{
			SshDataReader reader = new(value[_mlDsaSignatureLength..]);
			BigInteger r = reader.ReadMpint();
			BigInteger s = reader.ReadMpint();

			if (reader.Remaining != 0 || !TryWrite(r, ecdsaSignature[..FIELD_LENGTH]) || !TryWrite(s, ecdsaSignature[FIELD_LENGTH..]))
			{
				return false;
			}

			mlDsaSignature = value[.._mlDsaSignatureLength];

			return true;
		}
		catch (SshException)
		{
			return false;
		}
	}

	// A positive integer at the fixed width .NET takes.
	private static bool TryWrite(BigInteger number, Span<byte> destination)
	{
		if (number.Sign <= 0)
		{
			return false;
		}

		int count = number.GetByteCount(isUnsigned: true);

		if (count > destination.Length)
		{
			return false;
		}

		destination.Clear();

		return number.TryWriteBytes(destination[^count..], out _, isUnsigned: true, isBigEndian: true);
	}
}
