// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Protocol.KeyExchange;
using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>
/// Adds the built-in algorithms and key types with the verbs a consumer uses, strongest first.
/// </summary>
/// <remarks>
/// <para>
/// Legacy and experimental algorithms are not added: a consumer adds them. The two <c>@openssh.com</c> names of
/// AES-GCM are added although only an expired draft names them, which the project decided for these two alone.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.1; RFC 4344 section 4; RFC 5647 section 6; RFC 5656 section 10.1; RFC 6668 section 2; RFC 8332
/// section 3; RFC 9142 section 3; draft-miller-sshm-aes-gcm-01 section 2.
/// </para>
/// </remarks>
internal static class SshBuiltIns
{
	/// <summary>The owner the feature log records for what the libraries add.</summary>
	public const string OWNER = "GoldBull.Ssh.Protocol";

	/// <summary>Adds the built-ins to one client or server.</summary>
	/// <param name="builder">Its builder.</param>
	public static void Add(ISshBuilder builder) => builder.ConfigureAlgorithms(static scope =>
	{
		// Hybrids first: what is recorded today stays secret from a later quantum computer.
		// Gaps TRN-G36, ALG-G13.
		if (MLKem.IsSupported)
		{
			scope.AddKeyExchange(OWNER, SshHybridKeyExchange.MlKem1024NistP384).AddKeyExchange(OWNER, SshHybridKeyExchange.MlKem768NistP256);
		}

		scope
			// Gap ALG-G1.
			.AddKeyExchange(OWNER, SshEcdhKeyExchange.NistP521)
			.AddKeyExchange(OWNER, SshEcdhKeyExchange.NistP384)
			.AddKeyExchange(OWNER, SshEcdhKeyExchange.NistP256)
			.AddPublicKeyAlgorithm(OWNER, SshEcdsaAlgorithm.NistP521)
			.AddPublicKeyAlgorithm(OWNER, SshEcdsaAlgorithm.NistP384)
			.AddPublicKeyAlgorithm(OWNER, SshEcdsaAlgorithm.NistP256)
			.AddPublicKeyAlgorithm(OWNER, SshRsaAlgorithm.Sha512)
			.AddPublicKeyAlgorithm(OWNER, SshRsaAlgorithm.Sha256)
			.AddMac(OWNER, SshHmacSha2.Sha512)
			.AddMac(OWNER, SshHmacSha2.Sha256)
			.AddCompression(OWNER, new SshNoCompression())
			.AddKeyType(OWNER, SshEcdsaKeyType.NistP521)
			.AddKeyType(OWNER, SshEcdsaKeyType.NistP384)
			.AddKeyType(OWNER, SshEcdsaKeyType.NistP256)
			.AddKeyType(OWNER, new SshRsaKeyType());

		// Stronger first. At each strength the RFC name is ahead, so a peer that knows both is served by the RFC. The
		// AEAD name stays first of all, which puts the AEAD names at the head of the MAC lists as well.
		if (AesGcm.IsSupported)
		{
			scope
				.AddCipher(OWNER, SshAesGcmCipher.AeadAes256)
				.AddCipher(OWNER, SshAesGcmCipher.Aes256PrivateName)
				.AddCipher(OWNER, SshAesGcmCipher.AeadAes128)
				.AddCipher(OWNER, SshAesGcmCipher.Aes128PrivateName);
		}

		// Behind GCM: counter mode needs a MAC beside it.
		scope
			.AddCipher(OWNER, SshAesCtrCipher.Aes256)
			.AddCipher(OWNER, SshAesCtrCipher.Aes192)
			.AddCipher(OWNER, SshAesCtrCipher.Aes128);
	});
}
