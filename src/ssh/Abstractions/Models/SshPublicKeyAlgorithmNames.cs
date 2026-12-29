// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// Names of the public key algorithms, used for host keys and user keys, that the libraries offer by default.
/// </summary>
/// <remarks>
/// <para>
/// A public key algorithm name and the type name inside a key blob can differ: both RSA signature algorithms use keys
/// of type <see cref="SSH_RSA_KEY_TYPE"/>. For ECDSA the two are the same.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.6; RFC 5656 section 3; RFC 8332 section 3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshPublicKeyAlgorithmNames
{
	/// <summary>RSA signatures with SHA-512.</summary>
	public const string RSA_SHA2_512 = "rsa-sha2-512";

	/// <summary>RSA signatures with SHA-256.</summary>
	public const string RSA_SHA2_256 = "rsa-sha2-256";

	/// <summary>ECDSA on NIST P-256.</summary>
	public const string ECDSA_SHA2_NISTP256 = "ecdsa-sha2-nistp256";

	/// <summary>ECDSA on NIST P-384.</summary>
	public const string ECDSA_SHA2_NISTP384 = "ecdsa-sha2-nistp384";

	/// <summary>ECDSA on NIST P-521.</summary>
	public const string ECDSA_SHA2_NISTP521 = "ecdsa-sha2-nistp521";

	/// <summary>
	/// The key type of RSA keys. As a signature algorithm name it means signing with SHA-1, which is not offered by
	/// default.
	/// </summary>
	public const string SSH_RSA_KEY_TYPE = "ssh-rsa";
}
