// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// How a server verifies a client certificate.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 section 4.
/// </para>
/// </remarks>
public sealed class SshX509UserKeyOptions : SshX509TrustOptions
{
	/// <summary>Gets or sets which users a certificate may log in as.</summary>
	/// <value><see langword="null"/>, the default: no certificate authenticates a user.</value>
	public ISshX509UserMapper? UserMapper { get; set; }
}
