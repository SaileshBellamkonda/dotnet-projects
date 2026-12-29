// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Reads an OCSP response and says what it proves about one certificate. A response counts only when the issuer or a
/// responder the issuer named signed it, it names the certificate and its times hold.
/// </summary>
/// <remarks>Specification: RFC 6960 sections 3.2, 4.2.1 and 4.2.2.2.</remarks>
internal static class SshX509OcspResponse
{
	private const string BASIC_RESPONSE = "1.3.6.1.5.5.7.48.1.1";
	private const string OCSP_SIGNING = "1.3.6.1.5.5.7.3.9";
	private const int MAXIMUM_SIGNERS = 10;

	// How far clocks may differ, and how old a response without a next update may be. GoldBull design, as is the most
	// signers above: RFC 6960 sets no number.
	private static readonly TimeSpan Skew = TimeSpan.FromMinutes(5);
	private static readonly TimeSpan MaximumAge = TimeSpan.FromMinutes(5);

	private static readonly Asn1Tag Tag0 = new(TagClass.ContextSpecific, 0, isConstructed: true);
	private static readonly Asn1Tag Tag1 = new(TagClass.ContextSpecific, 1, isConstructed: true);

	/// <summary>Reads one response.</summary>
	/// <returns>Good or revoked, or <see langword="null"/> when the response proves nothing about the certificate.</returns>
	public static SshX509RevocationStatus? Read(ReadOnlyMemory<byte> response, X509Certificate2 certificate, X509Certificate2 issuer, DateTimeOffset now)
	{
		try
		{
			AsnReader outer = new AsnReader(response, AsnEncodingRules.DER).ReadSequence();

			// Only a successful response has a body (RFC 6960 section 4.2.1).
			if (!outer.ReadEnumeratedBytes().Span.SequenceEqual([(byte)0]))
			{
				return null;
			}

			AsnReader body = outer.ReadSequence(Tag0).ReadSequence();

			if (body.ReadObjectIdentifier() != BASIC_RESPONSE)
			{
				return null;
			}

			AsnReader basic = new AsnReader(body.ReadOctetString(), AsnEncodingRules.DER).ReadSequence();
			ReadOnlyMemory<byte> data = basic.ReadEncodedValue();
			ReadOnlyMemory<byte> algorithm = basic.ReadEncodedValue();
			byte[] signature = basic.ReadBitString(out _);

			if (!IsSigned(basic, data.Span, algorithm, signature, issuer, now))
			{
				return null;
			}

			return ReadData(new AsnReader(data, AsnEncodingRules.DER).ReadSequence(), certificate, issuer, now);
		}
		catch (Exception exception) when (exception is AsnContentException or CryptographicException)
		{
			return null;
		}
	}

	private static SshX509RevocationStatus? ReadData(AsnReader data, X509Certificate2 certificate, X509Certificate2 issuer, DateTimeOffset now)
	{
		if (data.PeekTag() == Tag0)
		{
			data.ReadEncodedValue();
		}

		// The responder's name or key hash; the signature has shown who it is.
		data.ReadEncodedValue();

		if (data.ReadGeneralizedTime() > now + Skew)
		{
			return null;
		}

		AsnReader responses = data.ReadSequence();

		if (data.HasData && HasCriticalExtension(data.ReadSequence(Tag1)))
		{
			return null;
		}

		SshX509RevocationStatus? found = null;

		while (responses.HasData)
		{
			SshX509RevocationStatus? status = ReadSingle(responses.ReadSequence(), certificate, issuer, now);

			if (status == SshX509RevocationStatus.Revoked)
			{
				return status;
			}

			found ??= status;
		}

		return found;
	}

	private static SshX509RevocationStatus? ReadSingle(AsnReader single, X509Certificate2 certificate, X509Certificate2 issuer, DateTimeOffset now)
	{
		if (!Names(single.ReadSequence(), certificate, issuer))
		{
			return null;
		}

		Asn1Tag choice = single.PeekTag();
		single.ReadEncodedValue();
		DateTimeOffset thisUpdate = single.ReadGeneralizedTime();
		DateTimeOffset? nextUpdate = null;

		if (single.HasData && single.PeekTag() == Tag0)
		{
			nextUpdate = single.ReadSequence(Tag0).ReadGeneralizedTime();
		}

		if (single.HasData && HasCriticalExtension(single.ReadSequence(Tag1)))
		{
			return null;
		}

		// Gap KEY-G22.
		bool current = thisUpdate <= now + Skew && (nextUpdate is { } next ? next >= now - Skew : thisUpdate >= now - MaximumAge - Skew);

		if (!current || choice.TagClass != TagClass.ContextSpecific)
		{
			return null;
		}

		// good [0], revoked [1], unknown [2]
		return choice.TagValue switch
		{
			0 => SshX509RevocationStatus.Good,
			1 => SshX509RevocationStatus.Revoked,
			_ => null,
		};
	}

	// The CertID of RFC 6960 section 4.1.1.
	private static bool Names(AsnReader id, X509Certificate2 certificate, X509Certificate2 issuer)
	{
		string hash = id.ReadSequence().ReadObjectIdentifier();
		byte[] name = id.ReadOctetString();
		byte[] key = id.ReadOctetString();
		ReadOnlyMemory<byte> serial = id.ReadIntegerBytes();

#pragma warning disable CA5350 // The identifier names the certificate and protects nothing.
		Func<byte[], byte[]>? digest = hash switch
		{
			SshX509OcspRequest.SHA1_IDENTIFIER => SHA1.HashData,
			"2.16.840.1.101.3.4.2.1" => SHA256.HashData,
			"2.16.840.1.101.3.4.2.2" => SHA384.HashData,
			"2.16.840.1.101.3.4.2.3" => SHA512.HashData,
			_ => null,
		};
#pragma warning restore CA5350

		return digest is not null
			&& serial.Span.SequenceEqual(certificate.SerialNumberBytes.Span)
			&& name.AsSpan().SequenceEqual(digest(certificate.IssuerName.RawData))
			&& key.AsSpan().SequenceEqual(digest(issuer.GetPublicKey()));
	}

	// The issuer signs itself, or a responder whose certificate the issuer signed for that purpose.
	private static bool IsSigned(
		AsnReader rest,
		ReadOnlySpan<byte> data,
		ReadOnlyMemory<byte> algorithm,
		ReadOnlySpan<byte> signature,
		X509Certificate2 issuer,
		DateTimeOffset now)
	{
		if (SshX509Signatures.Verify(issuer, algorithm, data, signature))
		{
			return true;
		}

		if (!rest.HasData)
		{
			return false;
		}

		AsnReader certificates = rest.ReadSequence(Tag0).ReadSequence();

		for (int index = 0; index < MAXIMUM_SIGNERS && certificates.HasData; index++)
		{
			using X509Certificate2 responder = X509CertificateLoader.LoadCertificate(certificates.ReadEncodedValue().Span);

			if (IsDelegate(responder, issuer, now) && SshX509Signatures.Verify(responder, algorithm, data, signature))
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsDelegate(X509Certificate2 responder, X509Certificate2 issuer, DateTimeOffset now)
	{
		if (now.UtcDateTime < responder.NotBefore.ToUniversalTime() || now.UtcDateTime > responder.NotAfter.ToUniversalTime())
		{
			return false;
		}

		if (!responder.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(static usage => usage.EnhancedKeyUsages[OCSP_SIGNING] is not null)
			|| !responder.IssuerName.RawData.AsSpan().SequenceEqual(issuer.SubjectName.RawData))
		{
			return false;
		}

		// Certificate: tbsCertificate, signatureAlgorithm, signatureValue (RFC 5280 section 4.1).
		AsnReader certificate = new AsnReader(responder.RawData, AsnEncodingRules.DER).ReadSequence();
		ReadOnlyMemory<byte> signed = certificate.ReadEncodedValue();
		ReadOnlyMemory<byte> algorithm = certificate.ReadEncodedValue();

		return SshX509Signatures.Verify(issuer, algorithm, signed.Span, certificate.ReadBitString(out _));
	}

	// Extension: extnID, critical DEFAULT FALSE, extnValue. None is understood here, so a critical one is refused.
	private static bool HasCriticalExtension(AsnReader tagged)
	{
		AsnReader extensions = tagged.ReadSequence();

		while (extensions.HasData)
		{
			AsnReader extension = extensions.ReadSequence();
			extension.ReadObjectIdentifier();

			if (extension.PeekTag() == Asn1Tag.Boolean && extension.ReadBoolean())
			{
				return true;
			}
		}

		return false;
	}
}
