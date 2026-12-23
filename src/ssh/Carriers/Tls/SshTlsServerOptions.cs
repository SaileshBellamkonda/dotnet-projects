// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// How a server takes the TLS layer under SSH.
/// </summary>
/// <remarks>
/// <para>
/// A client certificate only lets a client past TLS. It names no SSH user, and the client authenticates to SSH as
/// without it.
/// </para>
/// <para>
/// A layer takes a copy of these settings when it is made. The certificates stay the caller's, who keeps them as long as
/// the layer is used and disposes them.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTlsServerOptions
{
	/// <summary>Gets the certificate of the server, with its private key.</summary>
	/// <value>What chains it to its root comes from <see cref="IntermediateCertificates"/> and the stores of the system.</value>
	public required X509Certificate2 Certificate { get; init; }

	/// <summary>Gets the certificates between <see cref="Certificate"/> and its root, which the server sends with it.</summary>
	/// <value>
	/// Empty by default, which leaves them to the stores of the system. Add the intermediate certificates that came with
	/// the certificate, without their private keys and without the root; a client judges the chain against its own roots.
	/// </value>
	public X509Certificate2Collection IntermediateCertificates { get; } = [];

	/// <summary>Gets or sets whether a client has to present a certificate.</summary>
	/// <value><see langword="false"/> by default, which asks for none.</value>
	public bool RequireClientCertificate { get; set; }

	/// <summary>Gets the roots a client certificate can chain to.</summary>
	/// <value>
	/// Empty by default, which trusts the roots of the system; otherwise only these. The roots of the system include public
	/// ones, so name your own when the certificate is to limit who connects.
	/// </value>
	public X509Certificate2Collection ClientTrustedRoots { get; } = [];

	/// <summary>Gets or sets how revocation of a client certificate is checked.</summary>
	/// <value>
	/// <see cref="X509RevocationMode.Online"/> by default, which also refuses a certificate whose status cannot be found out.
	/// </value>
	public X509RevocationMode RevocationMode { get; set; } = X509RevocationMode.Online;

	/// <summary>Gets or sets the time the TLS handshake has.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the clock of the time limit.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets where the layer logs what it does.</summary>
	/// <value><see langword="null"/> logs nothing. No certificate, key or host name is logged.</value>
	public ILogger? Logger { get; set; }
}
