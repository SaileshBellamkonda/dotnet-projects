// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>Verifies <c>ssh-mldsa87-p384</c>. The ML-DSA signature and the ECDSA signature both have to be right.</summary>
/// <remarks>Specification: draft-ietf-sshm-composite-sigs-01 section 4.2.</remarks>
internal sealed class SshCompositeAlgorithm(ISshPostQuantumPlatform platform) : ISshPublicKeyAlgorithm
{
	public string Name => SshComposite.NAME;

	public string KeyType => SshComposite.NAME;

	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);
		Span<byte> ecdsaSignature = stackalloc byte[2 * SshComposite.FIELD_LENGTH];

		if (!platform.IsMlDsaSupported
			|| !SshComposite.TryReadPublicKey(publicKey.Blob.Span, out ReadOnlySpan<byte> mlDsaKey, out ECParameters ecdsaKey)
			|| !SshPostQuantumEncoding.TryRead(signature, SshComposite.NAME, out ReadOnlySpan<byte> value)
			|| !SshComposite.TryReadSignature(value, out ReadOnlySpan<byte> mlDsaSignature, ecdsaSignature))
		{
			return false;
		}

		try
		{
			byte[] message = SshComposite.Message(data);
			using MLDsa mlDsa = MLDsa.ImportMLDsaPublicKey(MLDsaAlgorithm.MLDsa87, mlDsaKey);
			using ECDsa ecdsa = ECDsa.Create(ecdsaKey);

			return platform.VerifyMlDsa(mlDsa, message, mlDsaSignature, SshComposite.Label)
				// Gap EXP-G31.
				&& ecdsa.VerifyData(message, ecdsaSignature, HashAlgorithmName.SHA384);
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			return false;
		}
	}
}
