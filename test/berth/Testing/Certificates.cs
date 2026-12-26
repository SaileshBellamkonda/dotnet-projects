// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed: the certificates are made when first used, not shipped.

#nullable enable

namespace GoldBull.Berth.Testing;

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

/// <summary>
/// A certificate authority and a server certificate for localhost that live as long as the test run, so that no private
/// key is committed.
/// </summary>
[PublicAPI]
[SuppressMessage("Naming", "CA1724:Type names should not match namespaces", Justification = "The name of the class that the copied tests use.")]
public sealed class Certificates
{
	private readonly string _baseDirectory = Path.Combine(TestSession.TempDirectoryPath, "ssl");

	private Certificates()
	{
		Directory.CreateDirectory(CaDirectory);
		Directory.CreateDirectory(ServerDirectory);
		Create();
	}

	/// <summary>Gets the certificates of the test run.</summary>
	public static Certificates Instance { get; } = new Certificates();

	/// <summary>Gets the directory of the certificate authority.</summary>
	public string CaDirectory => Path.Combine(_baseDirectory, "ca");

	/// <summary>Gets the directory of the server certificate and its key.</summary>
	public string ServerDirectory => Path.Combine(_baseDirectory, "server");

	/// <summary>Gets the path of a certificate file.</summary>
	/// <param name="directoryName">Either <c>ca</c> or <c>server</c>.</param>
	/// <param name="fileName">The file name.</param>
	/// <returns>The path of the file.</returns>
	/// <exception cref="ArgumentException">The directory is unknown.</exception>
	/// <exception cref="FileNotFoundException">The directory holds no such file.</exception>
	public string GetFilePath(string directoryName, string fileName)
	{
		string directoryPath = directoryName switch
		{
			"ca" => CaDirectory,
			"server" => ServerDirectory,
			_ => throw new ArgumentException($"Unknown directory: '{directoryName}'.", nameof(directoryName)),
		};

		string filePath = Path.Combine(directoryPath, fileName);
		return File.Exists(filePath) ? filePath : throw new FileNotFoundException($"File not found: '{filePath}'.");
	}

	private void Create()
	{
		DateTimeOffset notBefore = DateTimeOffset.UtcNow.AddDays(-1);
		DateTimeOffset notAfter = notBefore.AddDays(30);

		using RSA caKey = RSA.Create(2048);
		CertificateRequest caRequest = new("CN=Test CA", caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		caRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
		caRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
		caRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(caRequest.PublicKey, critical: false));
		using X509Certificate2 ca = caRequest.CreateSelfSigned(notBefore, notAfter);

		SubjectAlternativeNameBuilder names = new();
		names.AddDnsName("localhost");
		names.AddIpAddress(IPAddress.Loopback);

		using RSA serverKey = RSA.Create(2048);
		CertificateRequest serverRequest = new("CN=localhost", serverKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		serverRequest.CertificateExtensions.Add(names.Build());
		serverRequest.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(ca, includeKeyIdentifier: true, includeIssuerAndSerial: false));
		using X509Certificate2 server = serverRequest.Create(ca, notBefore, notAfter, RandomNumberGenerator.GetBytes(16));

		File.WriteAllText(Path.Combine(CaDirectory, "ca.crt"), ca.ExportCertificatePem());
		File.WriteAllText(Path.Combine(ServerDirectory, "server.crt"), server.ExportCertificatePem());
		File.WriteAllText(Path.Combine(ServerDirectory, "server.key"), serverKey.ExportPkcs8PrivateKeyPem());
	}
}
