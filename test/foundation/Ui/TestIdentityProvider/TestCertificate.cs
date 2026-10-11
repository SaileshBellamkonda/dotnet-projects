// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ui.TestIdentityProvider;

/// <summary>
/// The certificate a test serves a host over https with.
/// </summary>
public static class TestCertificate
{
	/// <summary>
	/// Makes a self-signed certificate for <c>localhost</c> and the IPv4 loopback address, valid for a day.
	/// </summary>
	/// <returns>The certificate with its private key. The caller disposes it.</returns>
	public static X509Certificate2 CreateForLoopback()
	{
		using RSA key = RSA.Create(2048);
		CertificateRequest request = new("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		SubjectAlternativeNameBuilder names = new();
		names.AddDnsName("localhost");
		names.AddIpAddress(IPAddress.Loopback);
		request.CertificateExtensions.Add(names.Build());

		DateTimeOffset now = DateTimeOffset.UtcNow;
		using X509Certificate2 selfSigned = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(1));

		// Loaded again from its export: not every platform can serve with the key as it was just created.
		return X509CertificateLoader.LoadPkcs12(selfSigned.Export(X509ContentType.Pfx), password: null);
	}
}
