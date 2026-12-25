// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// Names of the MAC algorithms the libraries offer by default.
/// </summary>
/// <remarks>
/// <para>
/// The <c>AEAD_AES</c> names, which also appear in the MAC lists, are in <see cref="SshCipherNames"/>.
/// </para>
/// <para>
/// Specification: RFC 6668 section 2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshMacNames
{
	/// <summary>HMAC with SHA-256.</summary>
	public const string HMAC_SHA2_256 = "hmac-sha2-256";

	/// <summary>HMAC with SHA-512.</summary>
	public const string HMAC_SHA2_512 = "hmac-sha2-512";
}
