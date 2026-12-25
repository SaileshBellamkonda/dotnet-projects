// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// How a client checks and answers the TLS layer under SSH.
/// </summary>
/// <remarks>
/// <para>
/// The server's certificate is always validated. It has to be in its validity period, name the server and chain to a
/// trusted root; no setting accepts any certificate. The host key of SSH is verified as well.
/// </para>
/// <para>
/// A connector takes a copy of these settings when it is made. The certificates stay the caller's, who keeps them as long
/// as the connector is used and disposes them.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTlsClientOptions
{
	/// <summary>Gets or sets the name the certificate has to carry.</summary>
	/// <value><see langword="null"/> takes the host of the target. A host name or an address; never empty.</value>
	public string? TargetHost { get; set; }

	/// <summary>Gets the roots a certificate can chain to.</summary>
	/// <value>Empty by default, which trusts the roots of the system; otherwise only these.</value>
	public X509Certificate2Collection TrustedRoots { get; } = [];

	/// <summary>Gets the certificates the client can present.</summary>
	/// <value>Empty by default. A server that asks for a certificate is given one of these, with its private key.</value>
	public X509Certificate2Collection ClientCertificates { get; } = [];

	/// <summary>Gets or sets how revocation of the server's certificate is checked.</summary>
	/// <value>
	/// <see cref="X509RevocationMode.Online"/> by default, which also refuses a certificate whose status cannot be found out.
	/// </value>
	public X509RevocationMode RevocationMode { get; set; } = X509RevocationMode.Online;

	/// <summary>Gets or sets the time the TLS handshake has.</summary>
	/// <value>30 seconds by default, counted from when the carrier under TLS is open.</value>
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the clock of the time limit.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets where the connector logs what it does.</summary>
	/// <value><see langword="null"/> logs nothing. No certificate, key or host name is logged.</value>
	public ILogger? Logger { get; set; }
}
