// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Fuzz;

/// <summary>An authority, a certificate it issued and its word that the certificate is good (RFC 6960 section 4.2.1).</summary>
internal sealed class X509Seeds : IDisposable
{
	private const string BASIC_RESPONSE = "1.3.6.1.5.5.7.48.1.1";
	private const string SHA1_HASH = "1.3.14.3.2.26";
	private const string ECDSA_WITH_SHA256 = "1.2.840.10045.4.3.2";

	public X509Seeds()
	{
		using ECDsa authorityKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using ECDsa leafKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest authority = new("CN=fuzz root", authorityKey, HashAlgorithmName.SHA256);
		authority.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
		Authority = authority.CreateSelfSigned(Now.AddDays(-30), Now.AddDays(365));
		CertificateRequest leaf = new("CN=alice", leafKey, HashAlgorithmName.SHA256);
		Leaf = leaf.Create(Authority, Now.AddDays(-1), Now.AddDays(30), [1, 2, 3, 4]);
		Response = Answer(Authority, Leaf, authorityKey);
	}

	/// <summary>Gets the time the response is judged at.</summary>
	public static DateTimeOffset Now { get; } = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

	public X509Certificate2 Authority { get; }

	public X509Certificate2 Leaf { get; }

	public byte[] Response { get; }

	public void Dispose()
	{
		Leaf.Dispose();
		Authority.Dispose();
	}

	private static byte[] Answer(X509Certificate2 authority, X509Certificate2 leaf, ECDsa key)
	{
		byte[] data = Data(authority, leaf);
		AsnWriter basic = new(AsnEncodingRules.DER);

		using (basic.PushSequence())
		{
			basic.WriteEncodedValue(data);

			using (basic.PushSequence())
			{
				basic.WriteObjectIdentifier(ECDSA_WITH_SHA256);
			}

			basic.WriteBitString(key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
		}

		AsnWriter response = new(AsnEncodingRules.DER);

		using (response.PushSequence())
		{
			// 0 is a successful response.
			response.WriteEncodedValue([0x0a, 0x01, 0x00]);

			using (response.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
			using (response.PushSequence())
			{
				response.WriteObjectIdentifier(BASIC_RESPONSE);
				response.WriteOctetString(basic.Encode());
			}
		}

		return response.Encode();
	}

	// ResponseData: who answers, when, and one answer for the one certificate, which is good.
	private static byte[] Data(X509Certificate2 authority, X509Certificate2 leaf)
	{
		AsnWriter writer = new(AsnEncodingRules.DER);

		using (writer.PushSequence())
		{
			using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 1, isConstructed: true)))
			{
				writer.WriteEncodedValue(authority.SubjectName.RawData);
			}

			writer.WriteGeneralizedTime(Now, omitFractionalSeconds: true);

			using (writer.PushSequence())
			using (writer.PushSequence())
			{
				using (writer.PushSequence())
				{
					using (writer.PushSequence())
					{
						writer.WriteObjectIdentifier(SHA1_HASH);
						writer.WriteNull();
					}

#pragma warning disable CA5350 // The identifier's hash is fixed by the protocol and protects nothing.
					writer.WriteOctetString(SHA1.HashData(authority.SubjectName.RawData));
					writer.WriteOctetString(SHA1.HashData(authority.GetPublicKey()));
#pragma warning restore CA5350
					writer.WriteInteger(leaf.SerialNumberBytes.Span);
				}

				writer.WriteNull(new Asn1Tag(TagClass.ContextSpecific, 0));
				writer.WriteGeneralizedTime(Now.AddHours(-2), omitFractionalSeconds: true);

				using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
				{
					writer.WriteGeneralizedTime(Now.AddDays(1), omitFractionalSeconds: true);
				}
			}
		}

		return writer.Encode();
	}
}
