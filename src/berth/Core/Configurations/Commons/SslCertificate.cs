// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Commons;

/// <summary>
/// Represents the SSL certificate files a module uses to enable SSL/TLS.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="SslCertificate" /> class.
/// </remarks>
/// <param name="certificateFilePath">The SSL certificate file.</param>
/// <param name="certificateKeyFilePath">The SSL certificate private key file.</param>
/// <param name="caCertificateFilePath">The CA certificate file.</param>
[PublicAPI]
public sealed class SslCertificate(
	FilePath certificateFilePath,
	FilePath certificateKeyFilePath,
	FilePath? caCertificateFilePath = null)
{
	/// <summary>
	/// Gets the SSL certificate file.
	/// </summary>
	public FilePath CertificateFilePath { get; } = certificateFilePath;

	/// <summary>
	/// Gets the SSL certificate private key file.
	/// </summary>
	public FilePath CertificateKeyFilePath { get; } = certificateKeyFilePath;

	/// <summary>
	/// Gets the CA certificate file.
	/// </summary>
	[CanBeNull]
	public FilePath? CaCertificateFilePath { get; } = caCertificateFilePath;
}
