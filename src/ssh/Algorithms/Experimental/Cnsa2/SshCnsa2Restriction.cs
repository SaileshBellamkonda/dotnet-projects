// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Algorithms.Experimental.MlDsa;
using GoldBull.Ssh.Algorithms.Experimental.MlKem;
using GoldBull.Ssh.Protocol.Algorithms;

namespace GoldBull.Ssh.Algorithms.Experimental.Cnsa2;

/// <summary>What the CNSA 2.0 profile allows.</summary>
/// <remarks>
/// <para>
/// A name alone proves nothing: of each algorithm only the implementation of these libraries is taken.
/// </para>
/// <para>
/// Specification: draft-becker-cnsa2-ssh-profile-08 sections 4.1, 5, 6 and 8.
/// </para>
/// </remarks>
internal sealed class SshCnsa2Restriction : ISshRestriction
{
	string ISshRestriction.Name => "CNSA 2.0";

	bool ISshRestriction.AllowsUnknownHostKeys => false;

	bool ISshRestriction.AllowsCipherChange => false;

	ISshKeyExchangeAlgorithm? ISshRestriction.Narrow(ISshKeyExchangeAlgorithm algorithm) =>
		algorithm is SshPureMlKemKeyExchange { Name: SshExperimentalAlgorithmNames.MLKEM1024_SHA384 } ? algorithm : null;

	ISshPublicKeyAlgorithm? ISshRestriction.Narrow(ISshPublicKeyAlgorithm algorithm) =>
		algorithm is SshMlDsaAlgorithm { Name: SshExperimentalAlgorithmNames.SSH_MLDSA_87 } ? algorithm : null;

	ISshCipherAlgorithm? ISshRestriction.Narrow(ISshCipherAlgorithm cipher) => cipher.Name switch
	{
		// Gap EXP-G18.
		SshCipherNames.AEAD_AES_256_GCM or SshCipherNames.AES256_GCM_PRIVATE_NAME => cipher as SshAesGcmCipher,
		_ => null,
	};

	// The only MAC of the profile is the one AEAD_AES_256_GCM brings itself.
	// Gap EXP-G20.
	ISshMacAlgorithm? ISshRestriction.Narrow(ISshMacAlgorithm mac) => null;

	// Gap EXP-G19.
	ISshCompressionAlgorithm? ISshRestriction.Narrow(ISshCompressionAlgorithm compression) => compression as SshNoCompression;

	ISshKeyType? ISshRestriction.Narrow(ISshKeyType keyType) =>
		keyType is SshMlDsaKeyType { Name: SshExperimentalAlgorithmNames.SSH_MLDSA_87 } ? keyType : null;

	// Gap EXP-G19.
	bool ISshRestriction.AllowsAuthenticationMethod(string name) => name is "publickey" or "password";

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshCnsa2Restriction;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshCnsa2Restriction).GetHashCode(StringComparison.Ordinal);
}
