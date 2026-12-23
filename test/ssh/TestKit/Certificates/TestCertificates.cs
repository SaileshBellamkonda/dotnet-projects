// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Ssh.TestKit.Servers;

namespace GoldBull.Ssh.TestKit.Certificates;

/// <summary>X.509 certificates made for one test run, for carriers that use TLS.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public static class TestCertificates
{
	private const string SERVER_AUTHENTICATION = "1.3.6.1.5.5.7.3.1";
	private const string CLIENT_AUTHENTICATION = "1.3.6.1.5.5.7.3.2";

	/// <summary>Makes a root authority of its own.</summary>
	/// <returns>The authority with its private key, which the caller disposes.</returns>
	public static X509Certificate2 Authority()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=GoldBull test root", key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));

		return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(30));
	}

	/// <summary>Issues an authority under another one.</summary>
	/// <param name="authority">The authority that issues it.</param>
	/// <returns>The intermediate authority with its private key, which the caller disposes.</returns>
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

	/// <summary>Issues a server certificate for one host name or address.</summary>
	/// <param name="authority">The authority that issues it.</param>
	/// <param name="host">The name or address the certificate carries.</param>
	/// <param name="firstDay">The first day it is valid, counted from now.</param>
	/// <param name="lastDay">The last day it is valid, counted from now.</param>
	/// <returns>The certificate with its private key, which the caller disposes.</returns>
	public static X509Certificate2 Server(X509Certificate2 authority, string host = PeerSshServer.HOST, int firstDay = -1, int lastDay = 1) =>
		Issue(authority, host, SERVER_AUTHENTICATION, firstDay, lastDay);

	/// <summary>Issues a certificate for a client to present.</summary>
	/// <param name="authority">The authority that issues it.</param>
	/// <returns>The certificate with its private key, which the caller disposes.</returns>
	public static X509Certificate2 Client(X509Certificate2 authority) => Issue(authority, "client.example", CLIENT_AUTHENTICATION, -1, 1);

	/// <summary>Issues a certificate that names a host but is for a client, not for a server.</summary>
	/// <param name="authority">The authority that issues it.</param>
	/// <param name="host">The name the certificate carries.</param>
	/// <returns>The certificate with its private key, which the caller disposes.</returns>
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
