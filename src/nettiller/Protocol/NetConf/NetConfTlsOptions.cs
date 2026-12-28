// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// How a NETCONF connection speaks TLS and trusts the server. TLS 1.2 is the oldest version that is spoken, whatever these say.
/// </summary>
/// <remarks>Specification: RFC 7589 sections 5, 6 and 8, updated by RFC 9918; the server identity rules are those of RFC 9525.</remarks>
public sealed class NetConfTlsOptions
{
	/// <summary>Gets or sets how the certificate of the server is trusted.</summary>
	/// <value><see cref="NetConfTrustMode.System"/> by default.</value>
	public NetConfTrustMode TrustMode { get; set; }

	/// <summary>Gets the pins: the SHA-256 of the subject public key info of a certificate, in base64.</summary>
	/// <value>Empty by default, at most 16. It has to be empty with <see cref="NetConfTrustMode.System"/> and must not be empty otherwise.</value>
	/// <remarks>
	/// A pin on the certificate of the server identifies its key, so its host name and validity period are not judged. A pin on an authority needs that certificate, sent by the server or in the certificate store of the system, a verified path from the certificate of the server to it,
	/// a validity period that holds now and the host name of the device. With <see cref="CheckRevocation"/>, a pinned intermediate authority also needs the root above it, sent or in that store, because no revocation list is fetched for a path without one.
	/// </remarks>
	public IList<string> ServerCertificatePins { get; } = [];

	/// <summary>Gets or sets the oldest TLS version that is offered.</summary>
	/// <value><see cref="SslProtocols.Tls12"/> by default, which also offers TLS 1.3; <see cref="SslProtocols.Tls13"/> offers TLS 1.3 alone. No other value is accepted.</value>
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "RFC 7589 section 8 requires TLS 1.2 or later; the default is that floor, and TLS 1.3 is offered beside it.")]
	public SslProtocols MinimumProtocol { get; set; } = SslProtocols.Tls12;

	/// <summary>Gets or sets the name that the certificate of the server has to hold, in place of the host of the call.</summary>
	/// <value><see langword="null"/> by default, which takes the host that the caller gave. A DNS name or an IP address.</value>
	public string? ServerName { get; set; }

	/// <summary>Gets or sets a value indicating whether the revocation of a certificate is checked.</summary>
	/// <value><see langword="true"/> by default: a certificate whose revocation status cannot be learned is refused.</value>
	/// <remarks>
	/// RFC 5280 path validation, which RFC 7589 section 5 requires, includes it. A certificate that matches a pin needs no check. Turn it off only where the responders cannot be reached and revocation is handled in another way.
	/// </remarks>
	public bool CheckRevocation { get; set; } = true;

	/// <summary>Gets or sets a value indicating whether every certificate of a server is accepted.</summary>
	/// <value><see langword="false"/> by default. It is allowed with <see cref="NetConfTrustMode.System"/> only.</value>
	/// <remarks>
	/// Every error is forgiven, a wrong name and an expired certificate included, so whoever answers reads and changes the traffic. RFC 7589 section 5 requires the connection to end instead. Each connection logs a warning.
	/// </remarks>
	public bool AllowUntrustedServerCertificate { get; set; }

	/// <summary>Gets or sets the time the TLS handshake may take.</summary>
	/// <value>10 seconds by default; more than zero and at most one hour. The time to connect is <see cref="NetTillerOptions.ConnectionTimeout"/>.</value>
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(10);

	/// <summary>Gets or sets the choice of a client certificate that the caller holds, for example in a certificate store or a hardware module.</summary>
	/// <value><see langword="null"/> by default, which takes the PEM texts of the credentials.</value>
	/// <remarks>
	/// <para>
	/// It is asked for the device of each call. A certificate that it returns replaces the PEM texts and the other secrets of the credentials, and it needs its private key. It stays the caller's: the package never disposes it, so it has to live
	/// as long as the connections that use it. <see langword="null"/> falls back to the PEM texts for that device.
	/// </para>
	/// <para>
	/// The thumbprint of the certificate is the identity of the credentials of the call: sessions, lockout counts and circuits of two certificates are never shared. On Windows the key has to be one that the TLS stack can use, which a key that
	/// only exists in memory is not.
	/// </para>
	/// </remarks>
	public Func<DeviceTarget, X509Certificate2?>? ClientCertificateSelector { get; set; }

	/// <summary>Gets or sets a value indicating whether TCP keep-alive probes are sent, so that a half-open connection is noticed.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool KeepAlive { get; set; } = true;

	/// <summary>Gets or sets the idle time before the first keep-alive probe and between probes.</summary>
	/// <value>30 seconds by default; from one second to one hour, in whole seconds.</value>
	public TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(30);
}
