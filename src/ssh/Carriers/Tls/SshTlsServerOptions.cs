// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// How a server takes the TLS layer under SSH.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTlsServerOptions
{
	/// <summary>Gets the certificate of the server, with its private key.</summary>
	/// <value>The caller keeps and disposes it.</value>
	public required X509Certificate2 Certificate { get; init; }

	/// <summary>Gets or sets whether a client has to present a certificate.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool RequireClientCertificate { get; set; }

	/// <summary>Gets the roots a client certificate can chain to.</summary>
	/// <value>Empty by default, which trusts the roots of the system; otherwise only these.</value>
	public X509Certificate2Collection ClientTrustedRoots { get; } = [];
}
