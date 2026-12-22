// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// What a revocation checker says about one certificate.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 5.
/// </para>
/// </remarks>
public enum SshX509RevocationStatus
{
	/// <summary>
	/// The status should be known and could not be had. The key is refused. This is the value of an unset result.
	/// </summary>
	Unavailable = 0,

	/// <summary>The certificate is not revoked, or its issuer offers no way to ask.</summary>
	Good = 1,

	/// <summary>The certificate is revoked.</summary>
	Revoked = 2,
}
