// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Carriers.Tls.Doubles;

/// <summary>Certificates made for one test run.</summary>
internal static class TestCertificates
{
	private const string SERVER_AUTHENTICATION = "1.3.6.1.5.5.7.3.1";
	private const string CLIENT_AUTHENTICATION = "1.3.6.1.5.5.7.3.2";

	public static X509Certificate2 Authority()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=GoldBull test root", key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));

		return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(30));
	}

	/// <summary>Issues an authority under another one, with its private key.</summary>
	public static X509Certificate2 Intermediate(X509Certificate2 authority)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=GoldBull test intermediate", key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: true, pathLengthConstraint: 0, critical: true));
		request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));

		using X509Certificate2 issued = request.Create(
			authority, DateTimeOffset.UtcNow.AddDays(-20), DateTimeOffset.UtcNow.AddDays(20), RandomNumberGenerator.GetBytes(12));

		return issued.CopyWithPrivateKey(key);
	}

	/// <summary>Issues a server certificate, with its private key, for one host name or address.</summary>
	public static X509Certificate2 Server(X509Certificate2 authority, string host = PeerSshServer.HOST, int firstDay = -1, int lastDay = 1) =>
		Issue(authority, host, SERVER_AUTHENTICATION, firstDay, lastDay);

	/// <summary>Issues a certificate, with its private key, for a client to present.</summary>
	public static X509Certificate2 Client(X509Certificate2 authority) => Issue(authority, "client.example", CLIENT_AUTHENTICATION, -1, 1);

	/// <summary>Issues a certificate that names the host but is for a client, not for a server.</summary>
	public static X509Certificate2 ClientNaming(X509Certificate2 authority, string host) => Issue(authority, host, CLIENT_AUTHENTICATION, -1, 1);

	private static X509Certificate2 Issue(X509Certificate2 authority, string host, string usage, int firstDay, int lastDay)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new($"CN={host}", key, HashAlgorithmName.SHA256);
		SubjectAlternativeNameBuilder names = new();

		if (IPAddress.TryParse(host, out IPAddress? address))
		{
			names.AddIpAddress(address);
		}
		else
		{
			names.AddDnsName(host);
		}

		request.CertificateExtensions.Add(names.Build());
		request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));

		using X509Certificate2 issued = request.Create(
			authority, DateTimeOffset.UtcNow.AddDays(firstDay), DateTimeOffset.UtcNow.AddDays(lastDay), RandomNumberGenerator.GetBytes(12));
		using X509Certificate2 keyed = issued.CopyWithPrivateKey(key);

		// Windows cannot use a key that was never stored for TLS, so the pair is loaded again.
		return X509CertificateLoader.LoadPkcs12(keyed.Export(X509ContentType.Pkcs12), password: null);
	}
}
