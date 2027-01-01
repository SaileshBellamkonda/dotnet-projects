// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// Verifies <c>ssh-ed25519</c> signatures: RFC 8709 sections 3 to 7, Ed25519 of RFC 8032.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8709 sections 3 to 7.
/// </para>
/// </remarks>
internal sealed class SshEd25519PublicKeyAlgorithm : ISshPublicKeyAlgorithm
{
	/// <inheritdoc/>
	public string Name => SshEd25519Encoding.NAME;

	/// <inheritdoc/>
	public string KeyType => SshEd25519Encoding.NAME;

	/// <inheritdoc/>
	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc/>
	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		Ed25519PublicKeyParameters? key = SshEd25519Encoding.DecodePublicKey(publicKey.Blob.Span);
		if (key is null || !SshEd25519Encoding.TryDecode(signature, SshEd25519Encoding.SIGNATURE_SIZE, out byte[] value))
		{
			return false;
		}

		Ed25519Signer verifier = new();
		verifier.Init(forSigning: false, key);
		verifier.BlockUpdate(data);
		return verifier.VerifySignature(value);
	}

	// The class holds no state, so a client and a server of one name that each add one add the same item.
	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is SshEd25519PublicKeyAlgorithm;

	/// <inheritdoc/>
	public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
}
