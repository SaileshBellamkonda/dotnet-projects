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
/// Specification: draft-ietf-sshm-cert-03 section 6; withdrawal by serial number is GoldBull design.
/// </para>
/// </remarks>
public sealed class SshCertificateAuthority
{
	/// <summary>Gets the key of the authority.</summary>
	/// <value>A plain public key; a certificate is never an authority.</value>
	public required SshPublicKey PublicKey { get; init; }

	/// <summary>Gets the principals the authority may certify.</summary>
	/// <value>
	/// Patterns with <c>*</c> and <c>?</c>. A verifier refuses an authority without any, unless
	/// <see cref="AllowsAnyPrincipal"/> is set.
	/// </value>
	public IList<string> Scope { get; } = [];

	/// <summary>Gets a value indicating whether an authority without a scope may certify every principal.</summary>
	/// <value><see langword="false"/> by default. It has no effect when <see cref="Scope"/> has patterns.</value>
	public bool AllowsAnyPrincipal { get; init; }

	/// <summary>Gets the withdrawn certificates of the authority.</summary>
	/// <value>
	/// Their serial numbers. A verifier reads this set at every login and host key check, so a number added to it, from any
	/// thread, holds for the checks that follow.
	/// </value>
	public ISet<ulong> RevokedSerials { get; } = new SshRevokedSerials();
}
