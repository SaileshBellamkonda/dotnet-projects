// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// Names of the key exchange methods the libraries offer by default.
/// </summary>
/// <remarks>
/// <para>
/// Algorithm names are case-sensitive strings. The contracts accept any valid name, so these constants are not the
/// full set: a consumer can register a method under another standard name or under <c>name@domain</c>.
/// </para>
/// <para>
/// Specification: RFC 5656 section 6.3; RFC 10042 section 2.3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshKeyExchangeNames
{
	/// <summary>The hybrid of ML-KEM-768 and ECDH on NIST P-256, offered where the platform supports ML-KEM.</summary>
	public const string MLKEM768_NISTP256_SHA256 = "mlkem768nistp256-sha256";

	/// <summary>The hybrid of ML-KEM-1024 and ECDH on NIST P-384, offered where the platform supports ML-KEM.</summary>
	public const string MLKEM1024_NISTP384_SHA384 = "mlkem1024nistp384-sha384";

	/// <summary>ECDH on NIST P-256.</summary>
	public const string ECDH_SHA2_NISTP256 = "ecdh-sha2-nistp256";

	/// <summary>ECDH on NIST P-384.</summary>
	public const string ECDH_SHA2_NISTP384 = "ecdh-sha2-nistp384";

	/// <summary>ECDH on NIST P-521.</summary>
	public const string ECDH_SHA2_NISTP521 = "ecdh-sha2-nistp521";
}
