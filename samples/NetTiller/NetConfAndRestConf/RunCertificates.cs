// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.NetConfAndRestConf;

/// <summary>An authority, a server certificate and a client certificate that are made in memory for one run.</summary>
internal sealed class RunCertificates : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="RunCertificates"/> class.</summary>
	/// <param name="clientName">The common name of the client certificate, which the server reads as the user name.</param>
	internal RunCertificates(string clientName)
	{
		DateTimeOffset now = DateTimeOffset.UtcNow;
		using RSA authorityKey = RSA.Create(2048);
		using RSA clientKey = RSA.Create(2048);

		CertificateRequest request = new("CN=sample-authority", authorityKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));
		Authority = request.CreateSelfSigned(now.AddHours(-1), now.AddDays(2));
		Server = Leaf("CN=localhost", ServerKey, "1.3.6.1.5.5.7.3.1", now);

		using X509Certificate2 client = Leaf($"CN={clientName}", clientKey, "1.3.6.1.5.5.7.3.2", now);
		ClientPem = client.ExportCertificatePem();
		ClientKeyPem = clientKey.ExportPkcs8PrivateKeyPem();
		ClientSha256 = SHA256.HashData(client.RawData);
	}

	/// <summary>Gets the client certificate.</summary>
	/// <value>In PEM.</value>
	internal string ClientPem { get; }

	/// <summary>Gets the private key of the client.</summary>
	/// <value>Unencrypted PKCS#8 in PEM.</value>
	internal string ClientKeyPem { get; }

	/// <summary>Gets the SHA-256 digest of the client certificate.</summary>
	/// <value>32 bytes.</value>
	internal byte[] ClientSha256 { get; }

	/// <summary>Gets the certificate of the authority.</summary>
	/// <value>Self-signed; it lives as long as this instance.</value>
	internal X509Certificate2 Authority { get; }

	/// <summary>Gets the server certificate.</summary>
	/// <value>Signed by the authority; it holds no private key.</value>
	internal X509Certificate2 Server { get; }

	/// <summary>Gets the private key of the server.</summary>
	/// <value>It lives as long as this instance.</value>
	internal RSA ServerKey { get; } = RSA.Create(2048);

	/// <summary>Gets the pin of the server certificate: the SHA-256 digest of its public key.</summary>
	/// <value>Base64.</value>
	internal string ServerPin => Convert.ToBase64String(SHA256.HashData(Server.PublicKey.ExportSubjectPublicKeyInfo()));

	/// <inheritdoc/>
	public void Dispose()
	{
		Server.Dispose();
		Authority.Dispose();
		ServerKey.Dispose();
	}

	private X509Certificate2 Leaf(string subject, RSA key, string usage, DateTimeOffset now)
	{
		CertificateRequest request = new(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		SubjectAlternativeNameBuilder names = new();
		names.AddIpAddress(IPAddress.Loopback);
		names.AddDnsName("localhost");
		request.CertificateExtensions.Add(names.Build());
		request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
		return request.Create(Authority, now.AddHours(-1), now.AddDays(1), RandomNumberGenerator.GetBytes(16));
	}
}
