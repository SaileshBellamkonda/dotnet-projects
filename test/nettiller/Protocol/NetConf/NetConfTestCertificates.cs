// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Certificates and keys that are made for one test and live in memory only. None carries revocation information unless a test names the address of a list.
/// </summary>
internal sealed class NetConfTestCertificates : IDisposable
{
	internal const string SERVER_USAGE = "1.3.6.1.5.5.7.3.1";

	internal const string CLIENT_USAGE = "1.3.6.1.5.5.7.3.2";

	/// <summary>The names of the loopback that a server certificate holds unless a test names others.</summary>
	internal static readonly string[] LoopbackNames = ["localhost", "127.0.0.1", "::1"];

	private readonly List<X509Certificate2> _made = [];

	private readonly string _run = Guid.NewGuid().ToString("N");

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

	internal X509Certificate2 SelfSigned(string[]? names = null, bool expired = false, bool commonNameOnly = false, string name = "netconf-test-server") =>
		Make(name, commonNameOnly ? [] : names ?? LoopbackNames, issuer: null, authority: false, expired, SERVER_USAGE);

	internal X509Certificate2 Authority(string name, X509Certificate2? issuer = null, Uri? revocationList = null) => Make(name, [], issuer, authority: true, expired: false, usage: null, revocationList);

	internal X509Certificate2 Server(X509Certificate2 issuer, string[]? names = null, bool expired = false, Uri? revocationList = null) =>
		Make("netconf-test-server", names ?? LoopbackNames, issuer, authority: false, expired, SERVER_USAGE, revocationList);

	internal X509Certificate2 Client(string name = "netconf-test-client", X509Certificate2? issuer = null) => Make(name, [], issuer, authority: false, expired: false, CLIENT_USAGE);

	private X509Certificate2 Make(string name, string[] names, X509Certificate2? issuer, bool authority, bool expired, string? usage, Uri? revocationList = null)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		// Windows keeps intermediate authorities in a store, so two runs must not share the name of an authority.
		CertificateRequest request = new(authority ? $"CN={name}-{_run}" : $"CN={name}", key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(authority, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));
		if (authority)
		{
			request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
		}
		else
		{
			if (names.Length > 0)
			{
				SubjectAlternativeNameBuilder alternatives = new();
				foreach (string alternative in names)
				{
					if (IPAddress.TryParse(alternative, out IPAddress? address))
					{
						alternatives.AddIpAddress(address);
					}
					else
					{
						alternatives.AddDnsName(alternative);
					}
				}

				request.CertificateExtensions.Add(alternatives.Build());
			}

			request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage!)], critical: false));
		}

		if (issuer is not null)
		{
			request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, includeKeyIdentifier: true, includeIssuerAndSerial: false));
		}

		if (revocationList is not null)
		{
			request.CertificateExtensions.Add(CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([revocationList.AbsoluteUri]));
		}

		// An issuer has to cover the whole period of what it signs.
		DateTimeOffset now = DateTimeOffset.UtcNow;
		DateTimeOffset from = now.AddDays(issuer is null ? -3 : -2);
		DateTimeOffset to = expired ? now.AddDays(-1) : now.AddDays(issuer is null ? 3 : 2);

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
