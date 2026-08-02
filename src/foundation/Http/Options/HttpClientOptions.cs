// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http.Options;

/// <summary>
/// Configuration options for <see cref="HttpClient"/> instances.
/// </summary>
/// <remarks>
/// <para>
/// Provides comprehensive configuration for HTTP clients including base URLs, authentication,
/// SSL certificate management, and verification control.
/// </para>
/// <para>
/// Use with <see cref="IHttpClientFactory"/> and <see cref="Validators.HttpClientOptionsValidator"/>
/// for validation and lifetime management.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = new HttpClientOptions
/// {
///     Url = new Uri("https://api.example.com"),
///     UserName = "admin",
///     Password = "secret123",
///     DisableSslVerification = false
/// };
/// </code>
/// </example>
/// <seealso cref="Validators.HttpClientOptionsValidator"/>
/// <seealso cref="IHttpClientFactory"/>
public sealed class HttpClientOptions
{
	/// <summary>
	/// Gets or sets the base URL for the HTTP client.
	/// </summary>
	/// <value>
	/// A <see cref="Uri"/> representing the root endpoint for all HTTP requests. Must be an absolute URI.
	/// </value>
	[Required]
	public required Uri Url { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether SSL certificate verification is disabled.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to disable SSL verification; otherwise, <see langword="false"/>. Default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// Disabling SSL verification should only be used in development/test environments with self-signed certificates.
	/// Never disable SSL verification in production environments.
	/// </remarks>
	public bool DisableSslVerification { get; set; }

	/// <summary>
	/// Gets or sets the username for basic authentication.
	/// </summary>
	/// <value>
	/// The username for basic authentication, or <see langword="null"/> if not required.
	/// </value>
	/// <remarks>
	/// When set, must be paired with <see cref="Password"/> for basic authentication to work.
	/// </remarks>
	public string? UserName { get; set; }

	/// <summary>
	/// Gets or sets the password for basic authentication.
	/// </summary>
	/// <value>
	/// The password for basic authentication, or <see langword="null"/> if not required.
	/// </value>
	/// <remarks>
	/// Store credentials securely using environment variables or secret management systems.
	/// Never hardcode passwords in source code.
	/// </remarks>
	public string? Password { get; set; }

	/// <summary>
	/// Gets or sets the path to a client SSL certificate file for mutual TLS authentication.
	/// </summary>
	/// <value>
	/// The file path to the client SSL certificate (.pfx or .pem), or <see langword="null"/> if not required.
	/// </value>
	/// <remarks>
	/// Used for mutual TLS (mTLS) authentication where the server requires client certificate validation.
	/// </remarks>
	public string? SslCertificatePath { get; set; }

	/// <summary>
	/// Gets or sets the path to a private key file for the SSL certificate.
	/// </summary>
	/// <value>
	/// The file path to the private key, or <see langword="null"/> if the key is embedded in the certificate file.
	/// </value>
	/// <remarks>
	/// Used when certificate and private key are stored in separate files (common with PEM format).
	/// Not required for PFX files which contain both certificate and key.
	/// </remarks>
	public string? SslCertificateKeyPath { get; set; }
}
