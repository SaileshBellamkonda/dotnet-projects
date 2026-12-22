// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>
/// Adds the legacy algorithms to a client or a server. Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// These algorithms are weak and are here for peers that have nothing else. They are offered after the algorithms
/// already there. RC4 is not among them and never is.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 6.3, 6.4 and 6.6; RFC 8332 section 3.3; RFC 9142 section 1.2.3.
/// </para>
/// </remarks>
public static class SshLegacyAlgorithmsBuilderExtensions
{
	/// <summary>Adds every algorithm of <see cref="SshLegacyAlgorithmNames"/>.</summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	/// <remarks>
	/// <para>
	/// Besides the ciphers, MAC algorithms and public key algorithms, it adds the <c>ssh-dss</c> key type and accepts
	/// RSA keys of 1024 bits and more instead of 2048. A client then signs with <c>ssh-rsa</c> for a server that takes
	/// nothing else.
	/// </para>
	/// <para>
	/// For that it replaces the <c>ssh-rsa</c> key type and the two <c>rsa-sha2</c> algorithms, which move behind the
	/// algorithms added before this call. A key signs with <c>ssh-rsa</c> when the key type read or made it; a key made
	/// with the constructor of <see cref="SshRsaPrivateKey"/> does not.
	/// </para>
	/// </remarks>
	public static ISshAlgorithmsBuilder AddLegacyAlgorithms(this ISshAlgorithmsBuilder scope, string owner)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		return scope
			.RemoveKeyType(owner, SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE)
			.AddKeyType(owner, new SshLegacyRsaKeyType())
			.AddKeyType(owner, new SshDsaKeyType())
			.RemovePublicKeyAlgorithm(owner, SshPublicKeyAlgorithmNames.RSA_SHA2_512)
			.RemovePublicKeyAlgorithm(owner, SshPublicKeyAlgorithmNames.RSA_SHA2_256)
			.AddPublicKeyAlgorithm(owner, new SshLegacyRsaAlgorithm(SshPublicKeyAlgorithmNames.RSA_SHA2_512, HashAlgorithmName.SHA512))
			.AddPublicKeyAlgorithm(owner, new SshLegacyRsaAlgorithm(SshPublicKeyAlgorithmNames.RSA_SHA2_256, HashAlgorithmName.SHA256))
			.AddPublicKeyAlgorithm(owner, new SshLegacyRsaAlgorithm(SshLegacyAlgorithmNames.SSH_RSA, HashAlgorithmName.SHA1))
			.AddPublicKeyAlgorithm(owner, new SshDsaAlgorithm())
			.AddCipher(owner, SshCbcCipher.Aes(SshLegacyAlgorithmNames.AES256_CBC, 32))
			.AddCipher(owner, SshCbcCipher.Aes(SshLegacyAlgorithmNames.AES192_CBC, 24))
			.AddCipher(owner, SshCbcCipher.Aes(SshLegacyAlgorithmNames.AES128_CBC, 16))
			.AddCipher(owner, SshCbcCipher.TripleDes())
			.AddMac(owner, new SshLegacyHmac(SshLegacyAlgorithmNames.HMAC_SHA1, HashAlgorithmName.SHA1, 20, 20))
			.AddMac(owner, new SshLegacyHmac(SshLegacyAlgorithmNames.HMAC_SHA1_96, HashAlgorithmName.SHA1, 20, 12))
			.AddMac(owner, new SshLegacyHmac(SshLegacyAlgorithmNames.HMAC_MD5, HashAlgorithmName.MD5, 16, 16))
			.AddMac(owner, new SshLegacyHmac(SshLegacyAlgorithmNames.HMAC_MD5_96, HashAlgorithmName.MD5, 16, 12))
			.UpdateAlgorithmOrder(owner, SshAlgorithmCategory.HostKey, Sha1Last);
	}

	// The SHA-2 algorithms replaced above are added again, on a second call behind the SHA-1 ones without this.
	private static IReadOnlyList<string> Sha1Last(IReadOnlyList<string> names) => [.. names.OrderBy(static name =>
		name is SshLegacyAlgorithmNames.SSH_RSA or SshLegacyAlgorithmNames.SSH_DSS)];
}
