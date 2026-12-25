// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Algorithms;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.KeyExchange;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Registry;

namespace GoldBull.Ssh.Profiles.Cnsa;

/// <summary>What the CNSA 1.0 profile allows.</summary>
/// <remarks>Specification: RFC 9212 sections 5, 6 and 7.</remarks>
internal sealed class SshCnsaRestriction : ISshRestriction
{
	private const string GROUP15_SHA512 = "diffie-hellman-group15-sha512";
	private const string GROUP16_SHA512 = "diffie-hellman-group16-sha512";

	string ISshRestriction.Name => "CNSA 1.0";

	bool ISshRestriction.AllowsUnknownHostKeys => false;

	bool ISshRestriction.AllowsCipherChange => false;

	// A name alone proves nothing: where the libraries have the algorithm, only their own implementation of it is taken.
	// The finite-field groups come from the application or another package.
	ISshKeyExchangeAlgorithm? ISshRestriction.Narrow(ISshKeyExchangeAlgorithm algorithm) => algorithm.Name switch
	{
		// Gap ALG-G17.
		SshKeyExchangeNames.ECDH_SHA2_NISTP384 => algorithm as SshEcdhKeyExchange,
		GROUP15_SHA512 or GROUP16_SHA512 => algorithm,
		_ => null,
	};

	ISshPublicKeyAlgorithm? ISshRestriction.Narrow(ISshPublicKeyAlgorithm algorithm) => algorithm.Name switch
	{
		SshPublicKeyAlgorithmNames.ECDSA_SHA2_NISTP384 => algorithm as SshEcdsaAlgorithm,
		SshPublicKeyAlgorithmNames.RSA_SHA2_512 => algorithm switch
		{
			SshCnsaRsaAlgorithm narrowed => narrowed,
			SshRsaAlgorithm own => new SshCnsaRsaAlgorithm(own),
			_ => null,
		},
		_ => null,
	};

	ISshCipherAlgorithm? ISshRestriction.Narrow(ISshCipherAlgorithm cipher) => cipher.Name switch
	{
		SshCipherNames.AEAD_AES_256_GCM or SshCipherNames.AES256_GCM_PRIVATE_NAME => cipher as SshAesGcmCipher,
		_ => null,
	};

	// The only MAC of the profile is the one AEAD_AES_256_GCM brings itself.
	ISshMacAlgorithm? ISshRestriction.Narrow(ISshMacAlgorithm mac) => null;

	ISshKeyType? ISshRestriction.Narrow(ISshKeyType keyType) => keyType.Name switch
	{
		SshPublicKeyAlgorithmNames.ECDSA_SHA2_NISTP384 => keyType as SshEcdsaKeyType,
		SshPublicKeyAlgorithmNames.SSH_RSA_KEY_TYPE => keyType switch
		{
			SshCnsaRsaKeyType narrowed => narrowed,
			SshRsaKeyType own => new SshCnsaRsaKeyType(own),
			_ => null,
		},
		_ => null,
	};

	bool ISshRestriction.AllowsAuthenticationMethod(string name) => name is "publickey" or "password";

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshCnsaRestriction;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshCnsaRestriction).GetHashCode(StringComparison.Ordinal);
}
