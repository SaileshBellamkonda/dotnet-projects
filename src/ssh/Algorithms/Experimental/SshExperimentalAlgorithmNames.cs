// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>
/// The names of the draft algorithms.
/// </summary>
/// <remarks>
/// <para>
/// The key exchange names are ML-KEM alone, not the hybrids the libraries offer by default.
/// </para>
/// <para>
/// Specification: draft-sfluhrer-ssh-mldsa-08 section 3; draft-ietf-sshm-composite-sigs-01 section 4.1;
/// draft-harrison-sshm-mlkem-04 section 3.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshExperimentalAlgorithmNames
{
	/// <summary>ML-DSA-44 host and user keys.</summary>
	public const string SSH_MLDSA_44 = "ssh-mldsa-44";

	/// <summary>ML-DSA-65 host and user keys.</summary>
	public const string SSH_MLDSA_65 = "ssh-mldsa-65";

	/// <summary>ML-DSA-87 host and user keys.</summary>
	public const string SSH_MLDSA_87 = "ssh-mldsa-87";

	/// <summary>Composite keys of ML-DSA-87 and ECDSA on nistp384.</summary>
	public const string SSH_MLDSA87_P384 = "ssh-mldsa87-p384";

	/// <summary>Key exchange with ML-KEM-512.</summary>
	public const string MLKEM512_SHA256 = "mlkem512-sha256";

	/// <summary>Key exchange with ML-KEM-768.</summary>
	public const string MLKEM768_SHA256 = "mlkem768-sha256";

	/// <summary>Key exchange with ML-KEM-1024.</summary>
	// Gap EXP-G11.
	public const string MLKEM1024_SHA384 = "mlkem1024-sha384";
}
