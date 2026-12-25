// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// What a verifier trusts.
/// </summary>
/// <remarks>
/// <para>
/// With no authority, no certificate is accepted.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 section 6.
/// </para>
/// </remarks>
public sealed class SshCertificateTrustOptions
{
	/// <summary>Gets the trusted authorities.</summary>
	/// <value>Empty by default.</value>
	public IList<SshCertificateAuthority> Authorities { get; } = [];

	/// <summary>Gets the signature algorithms an authority may sign with.</summary>
	/// <value>ECDSA and RSA with SHA-2 by default, without <c>ssh-rsa</c>.</value>
	public IList<string> AuthorityAlgorithms { get; } =
	[
		"ecdsa-sha2-nistp256",
		"ecdsa-sha2-nistp384",
		"ecdsa-sha2-nistp521",
		"rsa-sha2-256",
		"rsa-sha2-512",
	];

	/// <summary>Gets the certificate types that are accepted.</summary>
	/// <value>The RSA and ECDSA types of both forms by default, without DSA and without the composite type.</value>
	public IList<string> KeyTypes { get; } =
	[
		SshCertificateAlgorithmNames.SSH_RSA,
		SshCertificateAlgorithmNames.ECDSA_SHA2_NISTP256,
		SshCertificateAlgorithmNames.ECDSA_SHA2_NISTP384,
		SshCertificateAlgorithmNames.ECDSA_SHA2_NISTP521,
		SshCertificateAlgorithmNames.VENDOR_SSH_RSA,
		SshCertificateAlgorithmNames.VENDOR_ECDSA_SHA2_NISTP256,
		SshCertificateAlgorithmNames.VENDOR_ECDSA_SHA2_NISTP384,
		SshCertificateAlgorithmNames.VENDOR_ECDSA_SHA2_NISTP521,
	];

	/// <summary>Gets or sets what else withdraws a certificate, such as a revocation list kept elsewhere.</summary>
	/// <value><see langword="null"/> by default: only <see cref="SshCertificateAuthority.RevokedSerials"/> revoke.</value>
	public ISshCertificateRevocationChecker? RevocationChecker { get; set; }

	/// <summary>Gets or sets the limits on a certificate.</summary>
	/// <value>The defaults of <see cref="SshCertificateLimits"/>.</value>
	public SshCertificateLimits Limits { get; set; } = new();
}
