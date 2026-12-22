// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Algorithms;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Registry;

namespace GoldBull.Ssh.Profiles.Cnsa;

/// <summary>What the CNSA 1.0 profile allows.</summary>
/// <remarks>Specification: RFC 9212 sections 5, 6 and 7.</remarks>
internal sealed class SshCnsaRestriction : ISshRestriction
{
	private const string GROUP15_SHA512 = "diffie-hellman-group15-sha512";
	private const string GROUP16_SHA512 = "diffie-hellman-group16-sha512";

	// The private name of the same AES-GCM, which an application adds for peers that know no other (RFC 9212 section 5).
	private const string OPENSSH_AES256_GCM = "aes256-gcm@openssh.com";

	string ISshRestriction.Name => "CNSA 1.0";

	bool ISshRestriction.AllowsUnknownHostKeys => false;

	bool ISshRestriction.AllowsCipherChange => false;

	ISshKeyExchangeAlgorithm? ISshRestriction.Narrow(ISshKeyExchangeAlgorithm algorithm) =>
		algorithm.Name is SshKeyExchangeNames.ECDH_SHA2_NISTP384 or GROUP15_SHA512 or GROUP16_SHA512 ? algorithm : null;

	ISshPublicKeyAlgorithm? ISshRestriction.Narrow(ISshPublicKeyAlgorithm algorithm) => algorithm.Name switch
	{
		SshPublicKeyAlgorithmNames.ECDSA_SHA2_NISTP384 => algorithm,
		SshPublicKeyAlgorithmNames.RSA_SHA2_512 => algorithm as SshCnsaRsaAlgorithm ?? new SshCnsaRsaAlgorithm(algorithm),
		_ => null,
	};

	ISshCipherAlgorithm? ISshRestriction.Narrow(ISshCipherAlgorithm cipher) =>
		cipher.Name is SshCipherNames.AEAD_AES_256_GCM or OPENSSH_AES256_GCM ? cipher : null;

	// The only MAC of the profile is the one AEAD_AES_256_GCM brings itself.
	ISshMacAlgorithm? ISshRestriction.Narrow(ISshMacAlgorithm mac) => null;

	ISshKeyType? ISshRestriction.Narrow(ISshKeyType keyType) => keyType.Name switch
	{
		SshPublicKeyAlgorithmNames.ECDSA_SHA2_NISTP384 => keyType,
		SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE => keyType as SshCnsaRsaKeyType ?? new SshCnsaRsaKeyType(keyType),
		_ => null,
	};

	bool ISshRestriction.AllowsAuthenticationMethod(string name) => name is "publickey" or "password";
}
