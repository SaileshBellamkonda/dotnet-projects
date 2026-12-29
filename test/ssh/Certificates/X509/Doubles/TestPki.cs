// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509.Doubles;

/// <summary>What a certificate of the test authority carries. Unset members give a plain, valid leaf.</summary>
internal sealed record CertificateShape
{
	public DateTimeOffset NotBefore { get; init; } = TestAuthority.NOW.AddDays(-1);

	public DateTimeOffset NotAfter { get; init; } = TestAuthority.NOW.AddDays(30);

	/// <summary>The key usage, or <see langword="null"/> to leave the extension out.</summary>
	public X509KeyUsageFlags? KeyUsage { get; init; } = X509KeyUsageFlags.DigitalSignature;

	public string[] ExtendedKeyUsage { get; init; } = [];

	public string[] DnsNames { get; init; } = [];

	public IPAddress[] Addresses { get; init; } = [];

	public Uri? OcspResponder { get; init; }

	/// <summary>The bytes of a padding extension, to make a certificate of a chosen size.</summary>
	public int Padding { get; init; }
}

/// <summary>A certificate and its private key.</summary>
internal sealed class TestIdentity(X509Certificate2 certificate, AsymmetricAlgorithm key) : IDisposable
{
	public X509Certificate2 Certificate => certificate;

	public AsymmetricAlgorithm Key => key;

	public void Dispose()
	{
		certificate.Dispose();
		key.Dispose();
	}
}

/// <summary>A certification authority made by the test: a root, or an intermediate below another one.</summary>
internal sealed class TestAuthority : IDisposable
{
	/// <summary>The time the tests run at, for both ends.</summary>
	public static readonly DateTimeOffset NOW = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

	private readonly List<IDisposable> _issued = [];
	private readonly ECDsa _key;
	private int _serial = 1;

	private TestAuthority(X509Certificate2 certificate, ECDsa key, TestAuthority? parent)
	{
		Certificate = certificate;
		_key = key;
		Parent = parent;
	}

	public X509Certificate2 Certificate { get; }

	public TestAuthority? Parent { get; }

	public static TestAuthority CreateRoot(string name = "CN=test root")
	{
		ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = AuthorityRequest(new X500DistinguishedName(name), key);
		X509Certificate2 certificate = request.CreateSelfSigned(NOW.AddDays(-30), NOW.AddDays(365));

		return new TestAuthority(X509CertificateLoader.LoadCertificate(certificate.RawData), key, parent: null);
	}

	public TestAuthority CreateIntermediate(string name = "CN=test intermediate", DateTimeOffset? notAfter = null)
	{
		ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = AuthorityRequest(new X500DistinguishedName(name), key);
		TestAuthority authority = new(Sign(request, NOW.AddDays(-20), notAfter ?? NOW.AddDays(180)), key, this);
		_issued.Add(authority);

		return authority;
	}

	/// <summary>Issues a leaf with an ECDSA key on a curve.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The authority disposes what it issues.")]
	public TestIdentity Issue(string subject, CertificateShape? shape = null, ECCurve? curve = null)
	{
		ECDsa key = ECDsa.Create(curve ?? ECCurve.NamedCurves.nistP256);

		return Keep(new CertificateRequest(new X500DistinguishedName("CN=" + subject), key, HashAlgorithmName.SHA256), shape, key);
	}

	/// <summary>Issues a leaf with an RSA key.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The authority disposes what it issues.")]
	public TestIdentity IssueRsa(string subject, int bits, CertificateShape? shape = null)
	{
		RSA key = RSA.Create(bits);
		CertificateRequest request = new(new X500DistinguishedName("CN=" + subject), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

		return Keep(request, shape, key);
	}

	/// <summary>Issues a leaf with a DSA key, for the legacy name.</summary>
	public TestIdentity IssueDsa(string subject, DSA key)
	{
		PublicKey publicKey = PublicKey.CreateFromSubjectPublicKeyInfo(key.ExportSubjectPublicKeyInfo(), out _);

		return Keep(new CertificateRequest(new X500DistinguishedName("CN=" + subject), publicKey, HashAlgorithmName.SHA256), null, key);
	}

	/// <summary>Signs data as this authority does, with the signature as a DER sequence.</summary>
	public byte[] SignData(byte[] data, bool sha1 = false) =>
#pragma warning disable CA5350 // Only to show that such a signature is refused.
		_key.SignData(data, sha1 ? HashAlgorithmName.SHA1 : HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
#pragma warning restore CA5350

	public void Dispose()
	{
		foreach (IDisposable item in _issued)
		{
			item.Dispose();
		}

		Certificate.Dispose();
		_key.Dispose();
	}

	private static CertificateRequest AuthorityRequest(X500DistinguishedName name, ECDsa key)
	{
		CertificateRequest request = new(name, key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
		request.CertificateExtensions.Add(new X509KeyUsageExtension(
			X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.DigitalSignature,
			critical: true));
		request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));

		return request;
	}

	private TestIdentity Keep(CertificateRequest request, CertificateShape? shape, AsymmetricAlgorithm key)
	{
		CertificateShape wanted = shape ?? new CertificateShape();
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, 0, critical: true));

		if (wanted.KeyUsage is { } usage)
		{
			request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));
		}

		if (wanted.ExtendedKeyUsage.Length > 0)
		{
			OidCollection purposes = [];

			foreach (string purpose in wanted.ExtendedKeyUsage)
			{
				purposes.Add(new Oid(purpose));
			}

			request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(purposes, critical: false));
		}

		if (wanted.DnsNames.Length > 0 || wanted.Addresses.Length > 0)
		{
			SubjectAlternativeNameBuilder names = new();

			foreach (string name in wanted.DnsNames)
			{
				names.AddDnsName(name);
			}

			foreach (IPAddress address in wanted.Addresses)
			{
				names.AddIpAddress(address);
			}

			request.CertificateExtensions.Add(names.Build());
		}

		if (wanted.OcspResponder is { } responder)
		{
			request.CertificateExtensions.Add(new X509AuthorityInformationAccessExtension([responder.AbsoluteUri], caIssuersUris: null));
		}

		if (wanted.Padding > 0)
		{
			// A private extension that nothing reads.
			request.CertificateExtensions.Add(new X509Extension("1.3.6.1.4.1.55555.1", new byte[wanted.Padding], critical: false));
		}

		TestIdentity identity = new(Sign(request, wanted.NotBefore, wanted.NotAfter), key);
		_issued.Add(identity);

		return identity;
	}

	private X509Certificate2 Sign(CertificateRequest request, DateTimeOffset notBefore, DateTimeOffset notAfter)
	{
		byte[] serial = [0x10, (byte)(_serial >> 8), (byte)_serial++];

		return request.Create(Certificate.SubjectName, X509SignatureGenerator.CreateForECDsa(_key), notBefore, notAfter, serial);
	}
}
