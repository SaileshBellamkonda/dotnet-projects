// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Formats.Asn1;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>What one X.509 algorithm name asks of the certificate's key and of a signature.</summary>
/// <remarks>Specification: RFC 6187 section 3.</remarks>
internal sealed class SshX509Format
{
	private const string EC_PUBLIC_KEY = "1.2.840.10045.2.1";
	private const string RSA_ENCRYPTION = "1.2.840.113549.1.1.1";
	private const string DSA_KEY = "1.2.840.10040.4.1";

	// The fixed width of each half of an ssh-dss signature (RFC 4253 section 6.6).
	private const int DSA_PART = 20;

	private static readonly FrozenDictionary<string, SshX509Format> All = new SshX509Format[]
	{
		Ecdsa(SshX509AlgorithmNames.X509V3_ECDSA_SHA2_NISTP256, "1.2.840.10045.3.1.7", "nistp256"),
		Ecdsa(SshX509AlgorithmNames.X509V3_ECDSA_SHA2_NISTP384, "1.3.132.0.34", "nistp384"),
		Ecdsa(SshX509AlgorithmNames.X509V3_ECDSA_SHA2_NISTP521, "1.3.132.0.35", "nistp521"),
		new(SshX509AlgorithmNames.X509V3_RSA2048_SHA256, RSA_ENCRYPTION, "rsa-sha2-256", "rsa2048-sha256")
		{
			Hash = HashAlgorithmName.SHA256,
			MinimumRsaBits = 2048,
		},
		new(SshX509AlgorithmNames.X509V3_SSH_RSA, RSA_ENCRYPTION, "ssh-rsa", "ssh-rsa") { Hash = HashAlgorithmName.SHA1, MinimumRsaBits = 1024 },
		new(SshX509AlgorithmNames.X509V3_SSH_DSS, DSA_KEY, "ssh-dss", "ssh-dss") { Hash = HashAlgorithmName.SHA1 },
	}.ToFrozenDictionary(static format => format.Name, StringComparer.Ordinal);

	private SshX509Format(string name, string keyAlgorithm, string plainAlgorithm, string signatureName)
	{
		Name = name;
		KeyAlgorithm = keyAlgorithm;
		PlainAlgorithm = plainAlgorithm;
		SignatureName = signatureName;
	}

	/// <summary>Gets the algorithm name, which is also the format name of the blob.</summary>
	public string Name { get; }

	/// <summary>Gets the algorithm that a signer of the certificate's private key is asked for.</summary>
	public string PlainAlgorithm { get; }

	/// <summary>Gets the name a signature carries.</summary>
	public string SignatureName { get; }

	private string KeyAlgorithm { get; }

	private string? CurveOid { get; init; }

	private string? CurveName { get; init; }

	private HashAlgorithmName Hash { get; init; }

	private int MinimumRsaBits { get; init; }

	public static bool TryGet(string name, [NotNullWhen(true)] out SshX509Format? format) => All.TryGetValue(name, out format);

	/// <summary>Says whether the key of a certificate is of the kind the algorithm names.</summary>
	public bool Fits(X509Certificate2 certificate)
	{
		if (certificate.PublicKey.Oid.Value != KeyAlgorithm)
		{
			return false;
		}

		if (CurveOid is not null)
		{
			return Curve(certificate) == CurveOid;
		}

		if (KeyAlgorithm != DSA_KEY)
		{
			return true;
		}

		using DSA? dsa = certificate.GetDSAPublicKey();

		return dsa?.ExportParameters(includePrivateParameters: false).Q?.Length == DSA_PART;
	}

	/// <summary>Says whether the key is long enough; a key that fits can still be too short.</summary>
	public bool IsLongEnough(X509Certificate2 certificate)
	{
		if (MinimumRsaBits == 0)
		{
			return true;
		}

		using RSA? rsa = certificate.GetRSAPublicKey();

		return rsa?.KeySize >= MinimumRsaBits;
	}

	/// <summary>Writes the certificate's key as the plain SSH key a signer of its private key reports.</summary>
	public byte[] PlainKey(X509Certificate2 certificate)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);

		if (CurveName is not null)
		{
			using ECDsa ecdsa = certificate.GetECDsaPublicKey() ?? throw NotThatKey();
			ECPoint q = ecdsa.ExportParameters(includePrivateParameters: false).Q;
			writer.WriteString(PlainAlgorithm);
			writer.WriteString(CurveName);
			writer.WriteString((byte[])[4, .. q.X!, .. q.Y!]);
		}
		else if (KeyAlgorithm == RSA_ENCRYPTION)
		{
			using RSA rsa = certificate.GetRSAPublicKey() ?? throw NotThatKey();
			RSAParameters parameters = rsa.ExportParameters(includePrivateParameters: false);
			writer.WriteString("ssh-rsa");
			WriteNumbers(ref writer, parameters.Exponent!, parameters.Modulus!);
		}
		else
		{
			using DSA dsa = certificate.GetDSAPublicKey() ?? throw NotThatKey();
			DSAParameters parameters = dsa.ExportParameters(includePrivateParameters: false);
			writer.WriteString("ssh-dss");
			WriteNumbers(ref writer, parameters.P!, parameters.Q!, parameters.G!, parameters.Y!);
		}

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Checks a signature with the certificate's key.</summary>
	public bool Verify(X509Certificate2 certificate, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		if (CurveName is not null)
		{
			SshEcdsaAlgorithm plain = CurveName switch
			{
				"nistp256" => SshEcdsaAlgorithm.NistP256,
				"nistp384" => SshEcdsaAlgorithm.NistP384,
				_ => SshEcdsaAlgorithm.NistP521,
			};

			return plain.Verify(new SshPublicKey { KeyType = PlainAlgorithm, Blob = PlainKey(certificate) }, data, signature);
		}

		SshDataReader reader = new(signature);

		if (reader.ReadName() != SignatureName)
		{
			return false;
		}

		ReadOnlySpan<byte> value = reader.ReadString();

		if (reader.Remaining != 0)
		{
			return false;
		}

		if (KeyAlgorithm == DSA_KEY)
		{
			using DSA? dsa = certificate.GetDSAPublicKey();

			return value.Length == 2 * DSA_PART && dsa?.VerifyData(data, value, Hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation) == true;
		}

		using RSA? rsa = certificate.GetRSAPublicKey();

		if (rsa is null || value.Length > (rsa.KeySize + 7) / 8)
		{
			return false;
		}

		// s is sent without padding (RFC 6187 section 3.3), and .NET takes it at the length of the modulus.
		byte[] padded = new byte[(rsa.KeySize + 7) / 8];
		value.CopyTo(padded.AsSpan(padded.Length - value.Length));

		return rsa.VerifyData(data, padded, Hash, RSASignaturePadding.Pkcs1);
	}

	private static SshX509Format Ecdsa(string name, string curveOid, string curve) =>
		new(name, EC_PUBLIC_KEY, "ecdsa-sha2-" + curve, "ecdsa-sha2-" + curve) { CurveOid = curveOid, CurveName = curve };

	// The parameters of an EC key in a certificate name its curve (RFC 5480 section 2.1.1).
	private static string? Curve(X509Certificate2 certificate)
	{
		if (certificate.PublicKey.EncodedParameters is not { } parameters)
		{
			return null;
		}

		try
		{
			return new AsnReader(parameters.RawData, AsnEncodingRules.DER).ReadObjectIdentifier();
		}
		catch (AsnContentException)
		{
			return null;
		}
	}

	private static CryptographicException NotThatKey() => new("The certificate does not hold a key of the expected kind.");

	private static void WriteNumbers(ref SshDataWriter writer, params ReadOnlySpan<byte[]> numbers)
	{
		foreach (byte[] number in numbers)
		{
			writer.WriteMpint(new BigInteger(number, isUnsigned: true, isBigEndian: true));
		}
	}
}
