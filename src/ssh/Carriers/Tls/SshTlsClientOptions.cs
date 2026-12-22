// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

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
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTlsClientOptions
{
	/// <summary>Gets or sets the name the certificate has to carry.</summary>
	/// <value><see langword="null"/> takes the host of the target.</value>
	public string? TargetHost { get; set; }

	/// <summary>Gets the roots a certificate can chain to.</summary>
	/// <value>Empty by default, which trusts the roots of the system; otherwise only these.</value>
	public X509Certificate2Collection TrustedRoots { get; } = [];

	/// <summary>Gets the certificates the client can present.</summary>
	/// <value>Empty by default.</value>
	public X509Certificate2Collection ClientCertificates { get; } = [];

	/// <summary>Gets or sets how revocation of the server's certificate is checked.</summary>
	/// <value><see cref="X509RevocationMode.Online"/> by default.</value>
	public X509RevocationMode RevocationMode { get; set; } = X509RevocationMode.Online;
}
