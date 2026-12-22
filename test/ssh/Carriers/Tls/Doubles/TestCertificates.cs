// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Carriers.Tls.Doubles;

/// <summary>Certificates made for one test run.</summary>
internal static class TestCertificates
{
	public static X509Certificate2 Authority()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=GoldBull test root", key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));

		return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(30));
	}

	/// <summary>Issues a server certificate, with its private key, for one host name.</summary>
	public static X509Certificate2 Server(X509Certificate2 authority, string host = PeerSshServer.HOST, int firstDay = -1, int lastDay = 1)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new($"CN={host}", key, HashAlgorithmName.SHA256);
		SubjectAlternativeNameBuilder names = new();
		names.AddDnsName(host);
		request.CertificateExtensions.Add(names.Build());
		request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));

		using X509Certificate2 issued = request.Create(
			authority, DateTimeOffset.UtcNow.AddDays(firstDay), DateTimeOffset.UtcNow.AddDays(lastDay), RandomNumberGenerator.GetBytes(12));
		using X509Certificate2 keyed = issued.CopyWithPrivateKey(key);

		// Windows cannot use a key that was never stored for TLS, so the pair is loaded again.
		return X509CertificateLoader.LoadPkcs12(keyed.Export(X509ContentType.Pkcs12), password: null);
	}
}
