// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// What a certificate identifies.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 section 2.1.1.
/// </para>
/// </remarks>
public enum SshCertificateRole
{
	/// <summary>Neither.</summary>
	None = 0,

	/// <summary>A user.</summary>
	User = 1,

	/// <summary>A host.</summary>
	Host = 2,
}
