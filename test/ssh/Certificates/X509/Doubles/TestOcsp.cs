// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509.Doubles;

/// <summary>Builds OCSP responses, signed by the issuing authority itself.</summary>
internal static class TestOcsp
{
	private const string BASIC_RESPONSE = "1.3.6.1.5.5.7.48.1.1";
	private const string SHA1 = "1.3.14.3.2.26";
	private const string ECDSA_WITH_SHA256 = "1.2.840.10045.4.3.2";

	/// <summary>The response of RFC 6960 section 4.2.1 for one certificate.</summary>
	/// <param name="issuer">The authority that issued the certificate and, unless another is named, signs.</param>
	/// <param name="certificate">The certificate the response is about.</param>
	/// <param name="revoked">Whether it says revoked rather than good.</param>
	/// <param name="nextUpdate">The end of its life; a day after now by default.</param>
	/// <param name="signer">Who signs, to make a signature that does not verify.</param>
	public static byte[] Response(
		TestAuthority issuer,
		X509Certificate2 certificate,
		bool revoked = false,
		DateTimeOffset? nextUpdate = null,
		TestAuthority? signer = null)
	{
		byte[] data = ResponseData(issuer, certificate, revoked, nextUpdate ?? TestAuthority.NOW.AddDays(1));

		AsnWriter basic = new(AsnEncodingRules.DER);

		using (basic.PushSequence())
		{
			basic.WriteEncodedValue(data);

			using (basic.PushSequence())
			{
				basic.WriteObjectIdentifier(ECDSA_WITH_SHA256);
			}

			basic.WriteBitString((signer ?? issuer).SignData(data));
		}

		AsnWriter response = new(AsnEncodingRules.DER);

		using (response.PushSequence())
		{
			response.WriteEnumeratedValue(Status.Successful);

			using (response.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
			using (response.PushSequence())
			{
				response.WriteObjectIdentifier(BASIC_RESPONSE);
				response.WriteOctetString(basic.Encode());
			}
		}

		return response.Encode();
	}

	private static byte[] ResponseData(TestAuthority issuer, X509Certificate2 certificate, bool revoked, DateTimeOffset nextUpdate)
	{
		DateTimeOffset now = TestAuthority.NOW;
		AsnWriter writer = new(AsnEncodingRules.DER);

		using (writer.PushSequence())
		{
			// The responder is named by the issuer's subject.
			using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1, isConstructed: true)))
			{
				writer.WriteEncodedValue(issuer.Certificate.SubjectName.RawData);
			}

			writer.WriteGeneralizedTime(now, omitFractionalSeconds: true);

			using (writer.PushSequence())
			using (writer.PushSequence())
			{
				WriteCertificateId(writer, issuer.Certificate, certificate);

				if (revoked)
				{
					using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1, isConstructed: true)))
					{
						writer.WriteGeneralizedTime(now.AddHours(-1), omitFractionalSeconds: true);
					}
				}
				else
				{
					writer.WriteNull(new Asn1Tag(TagClass.ContextSpecific, 0));
				}

				writer.WriteGeneralizedTime(now.AddHours(-2), omitFractionalSeconds: true);

				using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
				{
					writer.WriteGeneralizedTime(nextUpdate, omitFractionalSeconds: true);
				}
			}
		}

		return writer.Encode();
	}

	// The CertID of RFC 6960 section 4.1.1: SHA-1 of the issuer's name and key, as the profile of RFC 5019 asks.
	private static void WriteCertificateId(AsnWriter writer, X509Certificate2 issuer, X509Certificate2 certificate)
	{
		using (writer.PushSequence())
		{
			using (writer.PushSequence())
			{
				writer.WriteObjectIdentifier(SHA1);
				writer.WriteNull();
			}

#pragma warning disable CA5350 // The identifier's hash is fixed by the protocol and protects nothing.
			writer.WriteOctetString(System.Security.Cryptography.SHA1.HashData(issuer.SubjectName.RawData));
			writer.WriteOctetString(System.Security.Cryptography.SHA1.HashData(issuer.GetPublicKey()));
#pragma warning restore CA5350
			writer.WriteInteger(certificate.SerialNumberBytes.Span);
		}
	}

	private enum Status
	{
		Successful = 0,
	}
}
