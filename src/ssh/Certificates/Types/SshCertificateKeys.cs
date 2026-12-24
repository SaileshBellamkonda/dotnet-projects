// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>Reads the key values of a certificate and checks signatures made with them.</summary>
/// <remarks>
/// <para>
/// Every value is checked before it is used: the size of a number before any arithmetic on it, a point against its curve
/// and the DSA values against their subgroup.
/// </para>
/// <para>
/// The size bounds of RSA and DSA keys are GoldBull design; the certificate draft gives none.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1, 3.1 and 3.2; RFC 4253 section 6.6; RFC 5656 section 3.1;
/// RFC 8332 section 3; draft-ietf-sshm-composite-sigs-01 section 4.1.2
/// (https://datatracker.ietf.org/doc/draft-ietf-sshm-composite-sigs/).
/// </para>
/// </remarks>
internal static class SshCertificateKeys
{
	// Gap EXP-G39.
	private const int MAXIMUM_RSA_BITS = 16384;
	private const int MINIMUM_DSA_BITS = 1024;
	private const int MAXIMUM_DSA_BITS = 3072;
	private const int DSA_SUBGROUP_BITS = 160;

	// An uncompressed point of nistp384: 0x04, x and y.
	private const int COMPOSITE_POINT_LENGTH = 1 + (2 * 48);

	/// <summary>Reads the public key fields that follow the nonce, and gives the plain public key they form.</summary>
	/// <exception cref="SshException">Thrown when the fields are damaged or hold a key that is not sound.</exception>
	public static SshPublicKey ReadSubject(ref SshDataReader reader, string plainType, int minimumRsaBits)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteString(plainType);

		switch (plainType)
		{
			case SshCertificateFormat.RSA:
				BigInteger exponent = reader.ReadMpint();
				BigInteger modulus = reader.ReadMpint();
				CheckRsa(exponent, modulus, minimumRsaBits);
				writer.WriteMpint(exponent);
				writer.WriteMpint(modulus);
				break;
			case SshCertificateFormat.DSA:
				BigInteger p = reader.ReadMpint();
				BigInteger q = reader.ReadMpint();
				BigInteger g = reader.ReadMpint();
				BigInteger y = reader.ReadMpint();
				CheckDsa(p, q, g, y);
				writer.WriteMpint(p);
				writer.WriteMpint(q);
				writer.WriteMpint(g);
				writer.WriteMpint(y);
				break;
			case SshCertificateFormat.COMPOSITE:
				ReadOnlySpan<byte> composite = reader.ReadString();
				CheckComposite(composite);
				writer.WriteString(composite);
				break;
			default:
				string curve = reader.ReadName();
				ReadOnlySpan<byte> point = reader.ReadString();
				CheckEcdsa(plainType, curve, point);
				writer.WriteString(curve);
				writer.WriteString(point);
				break;
		}

		return new SshPublicKey { KeyType = plainType, Blob = buffer.WrittenSpan.ToArray() };
	}

	/// <summary>Checks an RSA key that stands on its own, such as the key of an authority.</summary>
	/// <exception cref="SshException">Thrown when the key is damaged or not sound.</exception>
	public static void CheckRsaKey(ReadOnlySpan<byte> blob, int minimumRsaBits) => _ = Rsa(blob, minimumRsaBits);

	/// <summary>Says whether <paramref name="signature"/> is a signature of <paramref name="algorithm"/> over the data.</summary>
	/// <param name="key">A plain public key.</param>
	/// <param name="algorithm">The plain signature algorithm the signature must name.</param>
	/// <param name="data">What was signed.</param>
	/// <param name="signature">The signature blob.</param>
	/// <returns><see langword="false"/> also for a key or an algorithm that cannot be used.</returns>
	public static bool Verify(SshPublicKey key, string algorithm, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		if (!SshCertificateFormat.SignatureAlgorithms(key.KeyType).Contains(algorithm, StringComparer.Ordinal))
		{
			return false;
		}

		try
		{
			return key.KeyType switch
			{
				SshCertificateFormat.RSA => VerifyRsa(key, algorithm, data, signature),
				SshCertificateFormat.DSA => VerifyDsa(key, data, signature),
				"ecdsa-sha2-nistp256" => SshEcdsaAlgorithm.NistP256.Verify(key, data, signature),
				"ecdsa-sha2-nistp384" => SshEcdsaAlgorithm.NistP384.Verify(key, data, signature),
				"ecdsa-sha2-nistp521" => SshEcdsaAlgorithm.NistP521.Verify(key, data, signature),
				_ => false,
			};
		}
		catch (Exception exception) when (exception is SshException or CryptographicException)
		{
			return false;
		}
	}

	private static RSAParameters Rsa(ReadOnlySpan<byte> blob, int minimumRsaBits)
	{
		SshDataReader reader = new(blob);

		if (reader.ReadName() != SshCertificateFormat.RSA)
		{
			throw Unsound("The key is not an RSA key.");
		}

		BigInteger exponent = reader.ReadMpint();
		BigInteger modulus = reader.ReadMpint();
		CheckRsa(exponent, modulus, minimumRsaBits);

		return reader.Remaining != 0
			? throw Unsound("Data follows the RSA key.")
			: new RSAParameters { Exponent = Unsigned(exponent), Modulus = Unsigned(modulus) };
	}

	private static void CheckRsa(BigInteger exponent, BigInteger modulus, int minimumRsaBits)
	{
		if (exponent.Sign <= 0 || modulus.Sign <= 0 || exponent < 3 || exponent.IsEven || modulus <= exponent || modulus.IsEven
			|| modulus.GetBitLength() < minimumRsaBits || modulus.GetBitLength() > MAXIMUM_RSA_BITS)
		{
			throw Unsound("The RSA key has values or a size that are not accepted.");
		}
	}

	// The sizes are judged before any arithmetic, and both numbers belong to the subgroup of order q (NIST SP 800-89
	// section 5.3.1), so neither has a small order.
	private static void CheckDsa(BigInteger p, BigInteger q, BigInteger g, BigInteger y)
	{
		if (p.Sign <= 0 || p.IsEven || p.GetBitLength() < MINIMUM_DSA_BITS || p.GetBitLength() > MAXIMUM_DSA_BITS
			|| q.Sign <= 0 || q.IsEven || q.GetBitLength() != DSA_SUBGROUP_BITS
			|| g <= BigInteger.One || g >= p || y <= BigInteger.One || y >= p
			|| !BigInteger.ModPow(g, q, p).IsOne || !BigInteger.ModPow(y, q, p).IsOne)
		{
			throw Unsound("The DSA key has values or sizes that are not accepted.");
		}
	}

	// The ML-DSA-87 key, then the point as a string: any key of the right length is one for ML-DSA.
	private static void CheckComposite(ReadOnlySpan<byte> value)
	{
		int mlDsaLength = MLDsaAlgorithm.MLDsa87.PublicKeySizeInBytes;

		if (value.Length != mlDsaLength + sizeof(uint) + COMPOSITE_POINT_LENGTH)
		{
			throw Unsound("The composite key has not the length of its two parts.");
		}

		SshDataReader reader = new(value[mlDsaLength..]);
		ReadOnlySpan<byte> point = reader.ReadString();

		if (reader.Remaining != 0)
		{
			throw Unsound("Data follows the point of the composite key.");
		}

		CheckEcdsa("ecdsa-sha2-nistp384", "nistp384", point);
	}

	private static void CheckEcdsa(string plainType, string curve, ReadOnlySpan<byte> point)
	{
		(ECCurve named, string identifier, int length) = plainType switch
		{
			"ecdsa-sha2-nistp256" => (ECCurve.NamedCurves.nistP256, "nistp256", 32),
			"ecdsa-sha2-nistp384" => (ECCurve.NamedCurves.nistP384, "nistp384", 48),
			_ => (ECCurve.NamedCurves.nistP521, "nistp521", 66),
		};

		if (curve != identifier || point.Length != 1 + (2 * length) || point[0] != 4)
		{
			throw Unsound("The ECDSA key does not fit its curve.");
		}

		try
		{
			// The import refuses a point that is not on the curve.
			using ECDsa ecdsa = ECDsa.Create(new ECParameters
			{
				Curve = named,
				Q = new ECPoint { X = point.Slice(1, length).ToArray(), Y = point[(1 + length)..].ToArray() },
			});
		}
		catch (CryptographicException exception)
		{
			throw new SshException("The ECDSA key is not a point of its curve.", exception);
		}
	}

	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "ssh-rsa is verified only where a consumer turns it on.")]
	private static bool VerifyRsa(SshPublicKey key, string algorithm, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		// The size was judged by the limits when the certificate was read.
		RSAParameters parameters = Rsa(key.Blob.Span, minimumRsaBits: 0);
		SshDataReader reader = new(signature);

		if (reader.ReadName() != algorithm)
		{
			return false;
		}

		ReadOnlySpan<byte> value = reader.ReadString();
		int length = parameters.Modulus!.Length;

		if (reader.Remaining != 0 || value.Length > length)
		{
			return false;
		}

		byte[] padded = new byte[length];
		value.CopyTo(padded.AsSpan(length - value.Length));
		HashAlgorithmName hash = algorithm switch
		{
			SshCertificateFormat.RSA_SHA2_256 => HashAlgorithmName.SHA256,
			SshCertificateFormat.RSA_SHA2_512 => HashAlgorithmName.SHA512,
			_ => HashAlgorithmName.SHA1,
		};
		using RSA rsa = RSA.Create(parameters);

		return rsa.VerifyData(data, padded, hash, RSASignaturePadding.Pkcs1);
	}

	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "ssh-dss is verified only where a consumer turns it on.")]
	[SuppressMessage("Security", "CA5384:Do Not Use Digital Signature Algorithm (DSA)", Justification = "ssh-dss is DSA (RFC 4253 section 6.6).")]
	private static bool VerifyDsa(SshPublicKey key, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		SshDataReader values = new(key.Blob.Span);
		_ = values.ReadName();
		byte[] p = Unsigned(values.ReadMpint());
		byte[] q = Unsigned(values.ReadMpint());
		byte[] g = Unsigned(values.ReadMpint());
		byte[] y = Unsigned(values.ReadMpint());
		SshDataReader reader = new(signature);

		if (reader.ReadName() != SshCertificateFormat.DSA)
		{
			return false;
		}

		ReadOnlySpan<byte> pair = reader.ReadString();

		if (reader.Remaining != 0 || pair.Length != 2 * (DSA_SUBGROUP_BITS / 8))
		{
			return false;
		}

		using DSA dsa = DSA.Create(new DSAParameters { P = p, Q = q, G = Padded(g, p.Length), Y = Padded(y, p.Length) });

		return dsa.VerifyData(data, pair, HashAlgorithmName.SHA1, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
	}

	private static byte[] Unsigned(BigInteger value) => value.ToByteArray(isUnsigned: true, isBigEndian: true);

	private static byte[] Padded(byte[] value, int length)
	{
		byte[] padded = new byte[length];
		value.CopyTo(padded.AsSpan(length - value.Length));

		return padded;
	}

	private static SshException Unsound(string message) => new(message);
}
