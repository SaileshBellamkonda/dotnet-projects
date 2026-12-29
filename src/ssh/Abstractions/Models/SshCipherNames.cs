// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// Names of the ciphers the libraries offer by default.
/// </summary>
/// <remarks>
/// <para>
/// The two <c>AEAD_AES</c> names are negotiated in both the cipher and the MAC lists, and a connection uses them as
/// both or as neither. The two names that end in <c>@openssh.com</c> are the same ciphers in the cipher lists only.
/// </para>
/// <para>
/// Specification: RFC 4344 section 4; RFC 5647 section 6; draft-miller-sshm-aes-gcm-01 section 2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshCipherNames
{
	/// <summary>AES-128 in Galois/Counter Mode.</summary>
	public const string AEAD_AES_128_GCM = "AEAD_AES_128_GCM";

	/// <summary>AES-256 in Galois/Counter Mode.</summary>
	public const string AEAD_AES_256_GCM = "AEAD_AES_256_GCM";

	/// <summary>AES-128 in Galois/Counter Mode, under the name of the draft with its suffix.</summary>
	public const string AES128_GCM_PRIVATE_NAME = "aes128-gcm@openssh.com";

	/// <summary>AES-256 in Galois/Counter Mode, under the name of the draft with its suffix.</summary>
	public const string AES256_GCM_PRIVATE_NAME = "aes256-gcm@openssh.com";

	/// <summary>AES-128 in counter mode.</summary>
	public const string AES128_CTR = "aes128-ctr";

	/// <summary>AES-192 in counter mode.</summary>
	public const string AES192_CTR = "aes192-ctr";

	/// <summary>AES-256 in counter mode.</summary>
	public const string AES256_CTR = "aes256-ctr";
}
