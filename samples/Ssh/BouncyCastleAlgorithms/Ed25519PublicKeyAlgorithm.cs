// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// Verifies <c>ssh-ed25519</c> signatures: RFC 8709 sections 3 to 7, Ed25519 of RFC 8032.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8709 sections 3 to 7.
/// </para>
/// </remarks>
internal sealed class Ed25519PublicKeyAlgorithm : ISshPublicKeyAlgorithm
{
	/// <inheritdoc/>
	public string Name => Ed25519Blobs.NAME;

	/// <inheritdoc/>
	public string KeyType => Ed25519Blobs.NAME;

	/// <inheritdoc/>
	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	/// <inheritdoc/>
	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		Ed25519PublicKeyParameters? key = Ed25519Blobs.DecodePublicKey(publicKey.Blob.Span);
		if (key is null || !Ed25519Blobs.TryDecode(signature, Ed25519Blobs.SIGNATURE_SIZE, out byte[] value))
		{
			return false;
		}

		Ed25519Signer verifier = new();
		verifier.Init(forSigning: false, key);
		verifier.BlockUpdate(data);
		return verifier.VerifySignature(value);
	}
}
