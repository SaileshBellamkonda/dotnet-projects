// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The algorithm names of X.509 certificate keys. Each is also the format name in the public key blob.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 sections 3 and 4.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshX509AlgorithmNames
{
	/// <summary>ECDSA on nistp256 with SHA-256.</summary>
	public const string X509V3_ECDSA_SHA2_NISTP256 = "x509v3-ecdsa-sha2-nistp256";

	/// <summary>ECDSA on nistp384 with SHA-384.</summary>
	public const string X509V3_ECDSA_SHA2_NISTP384 = "x509v3-ecdsa-sha2-nistp384";

	/// <summary>ECDSA on nistp521 with SHA-512.</summary>
	public const string X509V3_ECDSA_SHA2_NISTP521 = "x509v3-ecdsa-sha2-nistp521";

	/// <summary>RSA of at least 2048 bits with SHA-256. Its signature is named <c>rsa2048-sha256</c>.</summary>
	public const string X509V3_RSA2048_SHA256 = "x509v3-rsa2048-sha256";

	/// <summary>RSA with SHA-1. Legacy, off unless it is added on its own.</summary>
	// Gap KEY-G15.
	public const string X509V3_SSH_RSA = "x509v3-ssh-rsa";

	/// <summary>DSA with SHA-1. Legacy, off unless it is added on its own.</summary>
	public const string X509V3_SSH_DSS = "x509v3-ssh-dss";
}
