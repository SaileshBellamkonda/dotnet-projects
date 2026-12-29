// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// How a client verifies a server certificate.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 section 4.
/// </para>
/// </remarks>
public sealed class SshX509HostKeyOptions : SshX509TrustOptions
{
	/// <summary>Gets or sets whether the certificate must name the host.</summary>
	/// <value>The default is <see langword="true"/>.</value>
	public bool CheckHostName { get; set; } = true;

	/// <summary>Gets or sets the name matcher.</summary>
	/// <value><see langword="null"/>, the default, for <see cref="SshX509SubjectAlternativeNameMatcher"/>.</value>
	public ISshX509NameMatcher? NameMatcher { get; set; }
}
