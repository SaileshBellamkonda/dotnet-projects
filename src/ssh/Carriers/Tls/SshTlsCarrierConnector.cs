// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// Reaches servers that expect SSH inside TLS.
/// </summary>
/// <remarks>
/// <para>
/// The connector opens the carrier under TLS, sets TLS up on it as a client and hands back the result, on which SSH runs
/// unchanged: TLS is checked before SSH sends its first byte, and SSH still verifies the host key.
/// </para>
/// <para>
/// The TLS versions and cipher suites are those of .NET and the operating system. An instance serves any number of
/// connects, also at once.
/// </para>
/// <para>
/// Specification: RFC 8446 section 2. Carrying SSH inside TLS is GoldBull design.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshTlsCarrierConnector : ISshCarrierConnector
{
	/// <summary>The name of this layer in <see cref="SshCarrierException.Layer"/>.</summary>
	public const string LAYER_NAME = "tls";

	private readonly ISshCarrierConnector _inner;
	private readonly string? _expectedName;
	private readonly X509Certificate2Collection _roots;
	private readonly X509Certificate2Collection _certificates;
	private readonly X509RevocationMode _revocation;
	private readonly TimeSpan _timeout;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshTlsCarrierConnector"/> class.
	/// </summary>
	/// <param name="options">The checks of the certificate; <see langword="null"/> keeps the defaults.</param>
	/// <param name="inner">What opens the carrier under TLS; <see langword="null"/> connects to the target over TCP.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="options"/> holds a setting that cannot be used, such as an empty expected name.
	/// </exception>
	public SshTlsCarrierConnector(SshTlsClientOptions? options = null, ISshCarrierConnector? inner = null)
	{
		options ??= new SshTlsClientOptions();
		SshTlsHandshake.Check(options.HandshakeTimeout, options.TimeProvider, nameof(options));

		if (options.TargetHost is string expected && !IsName(expected))
		{
			throw new ArgumentException("The expected name of the server is empty.", nameof(options));
		}

		_inner = inner ?? new SshTcpCarrierConnector();
		_expectedName = options.TargetHost;
		_roots = [.. options.TrustedRoots];
		_certificates = [.. options.ClientCertificates];
		_revocation = options.RevocationMode;
		_timeout = options.HandshakeTimeout;
		_time = options.TimeProvider;
		_logger = options.Logger;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// The certificate has to name <see cref="SshTlsClientOptions.TargetHost"/>, or without one the host or address of
	/// <paramref name="target"/> itself, whatever the carrier under TLS resolves it to. A target of another kind needs the
	/// option.
	/// </para>
	/// <para>
	/// A server that refuses the client's certificate may say so only after this call, in which case the first read of the
	/// carrier reports a lost connection.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="target"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshCarrierException">
	/// Thrown when TLS cannot be set up. For a certificate that is refused its inner exception is an
	/// <c>AuthenticationException</c>. A failure of the carrier under TLS is passed on as it is.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		return OpenAsync(target, cancellationToken);
	}

	// An empty name would leave the certificate's name unchecked, and a final dot is not part of a name.
	private static bool IsName(string name) => !string.IsNullOrWhiteSpace(name.TrimEnd('.'));

	private static string? NameOf(EndPoint target) => target switch
	{
		DnsEndPoint host => host.Host,

		// A certificate holds the address alone: neither the zone of a link-local address nor the mapped form.
		IPEndPoint { Address.IsIPv4MappedToIPv6: true } endpoint => endpoint.Address.MapToIPv4().ToString(),
		IPEndPoint endpoint => new IPAddress(endpoint.Address.GetAddressBytes()).ToString(),
		_ => null,
	};

	private async ValueTask<ISshCarrier> OpenAsync(EndPoint target, CancellationToken cancellationToken)
	{
		string? name = _expectedName ?? NameOf(target);

		if (name is null || !IsName(name))
		{
			throw new SshCarrierException("The target gives no name to check the certificate against.") { Layer = LAYER_NAME };
		}

		ISshCarrier inner = await _inner.ConnectAsync(target, cancellationToken).ConfigureAwait(false);

		return await SshTlsHandshake
			.RunAsync(inner, (tls, token) => tls.AuthenticateAsClientAsync(Settings(name), token), _timeout, _time, _logger, cancellationToken)
			.ConfigureAwait(false);
	}

	// No validation callback: the platform's judgement is final.
	private SslClientAuthenticationOptions Settings(string name)
	{
		SslClientAuthenticationOptions settings = new()
		{
			TargetHost = name,
			CertificateRevocationCheckMode = _revocation,
		};

		if (_roots.Count > 0)
		{
			settings.CertificateChainPolicy = SshTlsHandshake.TrustingOnly(_roots, _revocation);
		}

		if (_certificates.Count > 0)
		{
			settings.ClientCertificates = [.. _certificates];
		}

		return settings;
	}
}
