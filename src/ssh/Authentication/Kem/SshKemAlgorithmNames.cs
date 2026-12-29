// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// The names of KEM user authentication.
/// </summary>
/// <remarks>
/// <para>
/// An algorithm name says which KEM and confirmation is used; a key format name is the first string of a public key
/// blob. The names are provisional.
/// </para>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 sections 4.1 and 5.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshKemAlgorithmNames
{
	/// <summary>The authentication method.</summary>
	public const string METHOD = "publickey-kem";

	/// <summary>The ML-KEM-512 algorithm.</summary>
	public const string SSH_MLKEM_512_HMAC_SHA256 = "ssh-mlkem-512-hmac-sha256";

	/// <summary>The ML-KEM-768 algorithm.</summary>
	public const string SSH_MLKEM_768_HMAC_SHA256 = "ssh-mlkem-768-hmac-sha256";

	/// <summary>The ML-KEM-1024 algorithm.</summary>
	public const string SSH_MLKEM_1024_HMAC_SHA256 = "ssh-mlkem-1024-hmac-sha256";

	/// <summary>The ML-KEM-512 key format.</summary>
	public const string SSH_MLKEM_512 = "ssh-mlkem-512";

	/// <summary>The ML-KEM-768 key format.</summary>
	public const string SSH_MLKEM_768 = "ssh-mlkem-768";

	/// <summary>The ML-KEM-1024 key format.</summary>
	public const string SSH_MLKEM_1024 = "ssh-mlkem-1024";
}
