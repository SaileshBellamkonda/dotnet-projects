// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Certificates and keys that are made for one test and live in memory only.
/// </summary>
internal sealed class TestCertificates : IDisposable
{
	private const string SERVER_USAGE = "1.3.6.1.5.5.7.3.1";

	private readonly List<X509Certificate2> _made = [];

	// Windows keeps the certificates of authorities in its stores and finds an issuer there by its name, so the authorities of each instance have names of their own.
	private readonly string _run = Guid.NewGuid().ToString("N")[..8];

	private int _serial;

	public void Dispose()
	{
		foreach (X509Certificate2 certificate in _made)
		{
			certificate.Dispose();
		}
	}

	internal static string Pin(X509Certificate2 certificate) => Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));

	internal static string KeyPem(X509Certificate2 certificate)
	{
		using ECDsa key = certificate.GetECDsaPrivateKey()!;
		return key.ExportPkcs8PrivateKeyPem();
	}

	internal X509Certificate2 Client(string name) => Make(name, issuer: null, authority: false, expired: false, "1.3.6.1.5.5.7.3.2");

	internal X509Certificate2 SelfSigned(string host, bool expired = false) => Make(host, issuer: null, authority: false, expired, SERVER_USAGE);

	// lookup: the address that the certificate names for its issuer and for its revocation.
	internal X509Certificate2 Authority(string name, X509Certificate2? issuer = null, X509Certificate2? claiming = null, Uri? lookup = null) =>
		Make(name, issuer, authority: true, expired: false, usage: null, claiming, lookup);

	internal X509Certificate2 Server(string host, X509Certificate2 issuer, bool expired = false, string usage = SERVER_USAGE, Uri? lookup = null, bool commonNameOnly = false) => Make(host, issuer, authority: false, expired, usage, lookup: lookup, commonNameOnly: commonNameOnly);

	private X509Certificate2 Make(string name, X509Certificate2? issuer, bool authority, bool expired, string? usage, X509Certificate2? claiming = null, Uri? lookup = null, bool commonNameOnly = false)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		// The name of any other certificate is the host that it stands for.
		CertificateRequest request = new(authority ? $"CN={name}-{_run}" : $"CN={name}", key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(authority, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		// An impostor can claim the key identifier of the certificate that it copies.
		request.CertificateExtensions.Add(claiming?.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Single() ?? new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));
		if (authority)
		{
			request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
		}
		else
		{
			SubjectAlternativeNameBuilder names = new();
			if (IPAddress.TryParse(name, out IPAddress? address))
			{
				names.AddIpAddress(address);
			}
			else
			{
				names.AddDnsName(name);
			}

			if (!commonNameOnly)
			{
				request.CertificateExtensions.Add(names.Build());
			}

			request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage!)], critical: false));
		}

		if (issuer is not null)
		{
			request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, includeKeyIdentifier: true, includeIssuerAndSerial: false));
		}

		if (lookup is not null)
		{
			request.CertificateExtensions.Add(new X509AuthorityInformationAccessExtension([lookup.AbsoluteUri], [lookup.AbsoluteUri]));
			request.CertificateExtensions.Add(CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([lookup.AbsoluteUri]));
		}

		// An issuer has to cover the whole period of what it signs.
		DateTimeOffset now = DateTimeOffset.UtcNow;
		DateTimeOffset from = now.AddDays(issuer is null ? -30 : -20);
		DateTimeOffset to = expired ? now.AddDays(-1) : now.AddDays(issuer is null ? 30 : 20);

		// The period is taken anew for each certificate, so it is held to that of the issuer.
		if (issuer is not null && to > issuer.NotAfter)
		{
			to = issuer.NotAfter;
		}

		using X509Certificate2 created = issuer is null ? request.CreateSelfSigned(from, to) : request.Create(issuer, from.AddSeconds(++_serial), to, BitConverter.GetBytes(_serial));
		using X509Certificate2 keyed = issuer is null ? X509CertificateLoader.LoadCertificate(created.RawData).CopyWithPrivateKey(key) : created.CopyWithPrivateKey(key);

		// The TLS stack of Windows needs a key that was loaded, not one that was made.
		X509Certificate2 loaded = X509CertificateLoader.LoadPkcs12(keyed.Export(X509ContentType.Pkcs12), password: null, X509KeyStorageFlags.Exportable);
		_made.Add(loaded);
		return loaded;
	}
}
