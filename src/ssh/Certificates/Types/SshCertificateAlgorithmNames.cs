// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// The names of the certificate key types and public key algorithms.
/// </summary>
/// <remarks>
/// <para>
/// Each name exists twice: the registered one and the vendor one that came before it. The type string inside a
/// certificate is the name it was signed with. <c>rsa-sha2-256-cert</c>, <c>rsa-sha2-512-cert</c> and their vendor forms
/// are only negotiated; they are never the type of a certificate. The Ed25519 and Ed448 forms are not offered.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1 and 2.1.5.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshCertificateAlgorithmNames
{
	/// <summary>An RSA certificate; as an algorithm it signs with SHA-1.</summary>
	public const string SSH_RSA = "ssh-rsa-cert";

	/// <summary>An RSA certificate that signs with SHA-256.</summary>
	public const string RSA_SHA2_256 = "rsa-sha2-256-cert";

	/// <summary>An RSA certificate that signs with SHA-512.</summary>
	public const string RSA_SHA2_512 = "rsa-sha2-512-cert";

	/// <summary>A DSA certificate.</summary>
	public const string SSH_DSS = "ssh-dss-cert";

	/// <summary>An ECDSA certificate on nistp256.</summary>
	public const string ECDSA_SHA2_NISTP256 = "ecdsa-sha2-nistp256-cert";

	/// <summary>An ECDSA certificate on nistp384.</summary>
	public const string ECDSA_SHA2_NISTP384 = "ecdsa-sha2-nistp384-cert";

	/// <summary>An ECDSA certificate on nistp521.</summary>
	public const string ECDSA_SHA2_NISTP521 = "ecdsa-sha2-nistp521-cert";

	/// <summary><c>ssh-mldsa87-p384-cert</c>, the certificate of a composite key; it has no vendor form.</summary>
	public const string MLDSA87_P384 = "ssh-mldsa87-p384-cert";

	/// <summary>The vendor form of <see cref="SSH_RSA"/>.</summary>
	public const string VENDOR_SSH_RSA = "ssh-rsa-cert-v01@openssh.com";

	/// <summary>The vendor form of <see cref="RSA_SHA2_256"/>.</summary>
	public const string VENDOR_RSA_SHA2_256 = "rsa-sha2-256-cert-v01@openssh.com";

	/// <summary>The vendor form of <see cref="RSA_SHA2_512"/>.</summary>
	public const string VENDOR_RSA_SHA2_512 = "rsa-sha2-512-cert-v01@openssh.com";

	/// <summary>The vendor form of <see cref="SSH_DSS"/>.</summary>
	public const string VENDOR_SSH_DSS = "ssh-dss-cert-v01@openssh.com";

	/// <summary>The vendor form of <see cref="ECDSA_SHA2_NISTP256"/>.</summary>
	public const string VENDOR_ECDSA_SHA2_NISTP256 = "ecdsa-sha2-nistp256-cert-v01@openssh.com";

	/// <summary>The vendor form of <see cref="ECDSA_SHA2_NISTP384"/>.</summary>
	public const string VENDOR_ECDSA_SHA2_NISTP384 = "ecdsa-sha2-nistp384-cert-v01@openssh.com";

	/// <summary>The vendor form of <see cref="ECDSA_SHA2_NISTP521"/>.</summary>
	public const string VENDOR_ECDSA_SHA2_NISTP521 = "ecdsa-sha2-nistp521-cert-v01@openssh.com";
}
