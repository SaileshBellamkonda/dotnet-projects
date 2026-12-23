// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>An unsigned OCSP request for one certificate, without a nonce so that a responder can answer from a cache.</summary>
/// <remarks>Specification: RFC 6960 section 4.1.1.</remarks>
internal static class SshX509OcspRequest
{
	public const string SHA1_IDENTIFIER = "1.3.14.3.2.26";

	public static byte[] Write(X509Certificate2 certificate, X509Certificate2 issuer)
	{
		AsnWriter writer = new(AsnEncodingRules.DER);

		using (writer.PushSequence())
		using (writer.PushSequence())
		using (writer.PushSequence())
		using (writer.PushSequence())
		using (writer.PushSequence())
		{
			using (writer.PushSequence())
			{
				writer.WriteObjectIdentifier(SHA1_IDENTIFIER);
				writer.WriteNull();
			}

			// The identifier names the certificate and protects nothing; SHA-1 is what every responder takes.
#pragma warning disable CA5350
			writer.WriteOctetString(SHA1.HashData(certificate.IssuerName.RawData));
			writer.WriteOctetString(SHA1.HashData(issuer.GetPublicKey()));
#pragma warning restore CA5350
			writer.WriteInteger(certificate.SerialNumberBytes.Span);
		}

		return writer.Encode();
	}
}
