// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>
/// The names of the legacy algorithms, for removing or reordering what the package adds.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 sections 6.3, 6.4 and 6.6.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshLegacyAlgorithmNames
{
	/// <summary>RSA signatures with SHA-1.</summary>
	public const string SSH_RSA = "ssh-rsa";

	/// <summary>DSA signatures with SHA-1, and the type of DSA keys.</summary>
	public const string SSH_DSS = "ssh-dss";

	/// <summary>AES with a 128-bit key in CBC mode.</summary>
	public const string AES128_CBC = "aes128-cbc";

	/// <summary>AES with a 192-bit key in CBC mode.</summary>
	public const string AES192_CBC = "aes192-cbc";

	/// <summary>AES with a 256-bit key in CBC mode.</summary>
	public const string AES256_CBC = "aes256-cbc";

	/// <summary>Three-key triple DES in CBC mode.</summary>
	public const string TRIPLE_DES_CBC = "3des-cbc";

	/// <summary>HMAC with SHA-1.</summary>
	public const string HMAC_SHA1 = "hmac-sha1";

	/// <summary>The first 96 bits of HMAC with SHA-1.</summary>
	public const string HMAC_SHA1_96 = "hmac-sha1-96";

	/// <summary>HMAC with MD5.</summary>
	public const string HMAC_MD5 = "hmac-md5";

	/// <summary>The first 96 bits of HMAC with MD5.</summary>
	public const string HMAC_MD5_96 = "hmac-md5-96";
}
