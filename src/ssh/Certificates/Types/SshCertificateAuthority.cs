// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// A trusted certificate authority, what it may certify and what it has withdrawn.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 section 6.
/// </para>
/// </remarks>
public sealed class SshCertificateAuthority
{
	/// <summary>Gets the key of the authority.</summary>
	/// <value>A plain public key; a certificate is never an authority.</value>
	public required SshPublicKey PublicKey { get; init; }

	/// <summary>Gets the principals the authority may certify.</summary>
	/// <value>Patterns with <c>*</c> and <c>?</c>; empty allows any principal.</value>
	public IList<string> Scope { get; } = [];

	/// <summary>Gets the withdrawn certificates of the authority.</summary>
	/// <value>Their serial numbers.</value>
	public ISet<ulong> RevokedSerials { get; } = new HashSet<ulong>();
}
