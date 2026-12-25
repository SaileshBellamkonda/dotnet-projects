// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>Checks a signature of a certificate authority or responder: RSA PKCS #1 or ECDSA with SHA-2.</summary>
/// <remarks>Specification: RFC 5280 section 4.1.1.2; RFC 6960 section 4.3.</remarks>
internal static class SshX509Signatures
{
	public static bool Verify(X509Certificate2 signer, ReadOnlyMemory<byte> algorithmIdentifier, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		string algorithm = new AsnReader(algorithmIdentifier, AsnEncodingRules.DER).ReadSequence().ReadObjectIdentifier();

		// SHA-1 is left out on purpose.
		(bool Ecdsa, HashAlgorithmName Hash)? known = algorithm switch
		{
			"1.2.840.10045.4.3.2" => (true, HashAlgorithmName.SHA256),
			"1.2.840.10045.4.3.3" => (true, HashAlgorithmName.SHA384),
			"1.2.840.10045.4.3.4" => (true, HashAlgorithmName.SHA512),
			"1.2.840.113549.1.1.11" => (false, HashAlgorithmName.SHA256),
			"1.2.840.113549.1.1.12" => (false, HashAlgorithmName.SHA384),
			"1.2.840.113549.1.1.13" => (false, HashAlgorithmName.SHA512),
			_ => null,
		};

		if (known is not { } use)
		{
			return false;
		}

		if (use.Ecdsa)
		{
			using ECDsa? ecdsa = signer.GetECDsaPublicKey();

			return ecdsa?.VerifyData(data, signature, use.Hash, DSASignatureFormat.Rfc3279DerSequence) == true;
		}

		using RSA? rsa = signer.GetRSAPublicKey();

		return rsa?.VerifyData(data, signature, use.Hash, RSASignaturePadding.Pkcs1) == true;
	}
}
