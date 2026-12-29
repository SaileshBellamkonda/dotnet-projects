// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// What a known host entry says about its key.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 4.1.
/// </para>
/// </remarks>
public enum SshKnownHostKind
{
	/// <summary>The key is a host key of the server.</summary>
	Trusted,

	/// <summary>The key signs the certificates of the server's host keys.</summary>
	CertificateAuthority,

	/// <summary>The key must not be accepted.</summary>
	Revoked,
}
