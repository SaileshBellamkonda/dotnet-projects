// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Says whether a server certificate names the host the client connects to.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 section 4.
/// </para>
/// </remarks>
public interface ISshX509NameMatcher
{
	/// <summary>Checks a certificate against a host.</summary>
	/// <param name="certificate">The server's certificate.</param>
	/// <param name="hostName">The host name or address as the caller gave it.</param>
	/// <returns><see langword="true"/> when the certificate is for the host.</returns>
	bool Matches(X509Certificate2 certificate, string hostName);
}
