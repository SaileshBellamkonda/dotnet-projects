// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// The names of the algorithms of this package.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 8; RFC 4419 section 4; RFC 8268 section 3; RFC 8709 section 3; RFC 8731 sections 1 and 3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshBouncyCastleAlgorithmNames
{
	/// <summary>The key exchange of RFC 8731 on curve25519 with SHA-256.</summary>
	public const string CURVE25519_SHA256 = "curve25519-sha256";

	/// <summary>The earlier name of <see cref="CURVE25519_SHA256"/>, which RFC 8731 section 1 calls the same method.</summary>
	public const string CURVE25519_SHA256_EARLIER = "curve25519-sha256@libssh.org";

	/// <summary>Diffie-Hellman with the 2048-bit group of RFC 3526 and SHA-256.</summary>
	public const string DIFFIE_HELLMAN_GROUP14_SHA256 = "diffie-hellman-group14-sha256";

	/// <summary>Diffie-Hellman with the 4096-bit group of RFC 3526 and SHA-512.</summary>
	public const string DIFFIE_HELLMAN_GROUP16_SHA512 = "diffie-hellman-group16-sha512";

	/// <summary>Diffie-Hellman with the 8192-bit group of RFC 3526 and SHA-512.</summary>
	public const string DIFFIE_HELLMAN_GROUP18_SHA512 = "diffie-hellman-group18-sha512";

	/// <summary>Diffie-Hellman group exchange of RFC 4419 with SHA-256.</summary>
	public const string DIFFIE_HELLMAN_GROUP_EXCHANGE_SHA256 = "diffie-hellman-group-exchange-sha256";

	/// <summary>Diffie-Hellman with the 1024-bit Oakley group 2 and SHA-1. Weak.</summary>
	public const string DIFFIE_HELLMAN_GROUP1_SHA1 = "diffie-hellman-group1-sha1";

	/// <summary>Diffie-Hellman with the 2048-bit group of RFC 3526 and SHA-1. Weak.</summary>
	public const string DIFFIE_HELLMAN_GROUP14_SHA1 = "diffie-hellman-group14-sha1";

	/// <summary>Diffie-Hellman group exchange of RFC 4419 with SHA-1. Weak.</summary>
	public const string DIFFIE_HELLMAN_GROUP_EXCHANGE_SHA1 = "diffie-hellman-group-exchange-sha1";

	/// <summary>The Ed25519 key type and signature algorithm of RFC 8709.</summary>
	public const string SSH_ED25519 = "ssh-ed25519";
}
