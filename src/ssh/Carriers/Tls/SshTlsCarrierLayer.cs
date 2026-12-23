// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// Takes TLS on a carrier a server accepted.
/// </summary>
/// <remarks>
/// <para>
/// The TLS versions and cipher suites are those of .NET and the operating system. An instance is safe to use from several
/// threads at once.
/// </para>
/// <para>
/// Specification: RFC 8446 section 2. Carrying SSH inside TLS is GoldBull design.
/// </para>
/// </remarks>
public sealed class SshTlsCarrierLayer : ISshCarrierLayer
{
	private readonly SslStreamCertificateContext _certificate;
	private readonly bool _requireClientCertificate;
	private readonly X509Certificate2Collection _clientRoots;
	private readonly X509RevocationMode _revocation;
	private readonly TimeSpan _timeout;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshTlsCarrierLayer"/> class.
	/// </summary>
	/// <param name="options">The certificate and the checks.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="options"/> is <see langword="null"/>, the certificate has no private key, a client
	/// certificate is required and no root is named to judge it by, or another setting cannot be used.
	/// </exception>
	public SshTlsCarrierLayer(SshTlsServerOptions options)
	{
		if (options?.Certificate is not { HasPrivateKey: true })
		{
			throw new ArgumentException("A certificate with its private key is required.", nameof(options));
		}

		SshTlsHandshake.Check(options.HandshakeTimeout, options.TimeProvider, nameof(options));

		// The roots of the system include public ones, so anyone could present a certificate that passes.
		if (options.RequireClientCertificate && options.ClientTrustedRoots.Count == 0)
		{
			throw new ArgumentException("A required client certificate needs the roots it can chain to.", nameof(options));
		}

		// Built once, from what is given and what the system holds: no handshake waits for a certificate to be fetched.
		_certificate = SslStreamCertificateContext.Create(options.Certificate, [.. options.IntermediateCertificates], offline: true);
		_requireClientCertificate = options.RequireClientCertificate;
		_clientRoots = [.. options.ClientTrustedRoots];
		_revocation = options.RevocationMode;
		_timeout = options.HandshakeTimeout;
		_time = options.TimeProvider;
		_logger = options.Logger;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="inner"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshCarrierException">
	/// Thrown when TLS cannot be set up, also because the client presents no acceptable certificate where one is required.
	/// A failure of the carrier under TLS is passed on as it is.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public ValueTask<ISshCarrier> AcceptAsync(ISshCarrier inner, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(inner);

		return SshTlsHandshake.RunAsync(
			inner,
			(tls, token) => tls.AuthenticateAsServerAsync(Settings(), token),
			_timeout,
			_time,
			_logger,
			cancellationToken);
	}

	// No validation callback: a required certificate that is missing or not trusted fails the handshake.
	private SslServerAuthenticationOptions Settings()
	{
		SslServerAuthenticationOptions settings = new()
		{
			ServerCertificateContext = _certificate,
			ClientCertificateRequired = _requireClientCertificate,
			CertificateRevocationCheckMode = _revocation,
		};

		if (_requireClientCertificate)
		{
			X509ChainPolicy policy = SshTlsHandshake.TrustingOnly(_clientRoots, _revocation);

			// What an unknown client presents does not get to send the server to fetch certificates.
			policy.DisableCertificateDownloads = true;
			settings.CertificateChainPolicy = policy;
		}

		return settings;
	}
}
