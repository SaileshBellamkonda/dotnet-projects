// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The ECDSA signature algorithms on the NIST curves.</summary>
/// <remarks>Specification: RFC 5656 section 3.1.</remarks>
public sealed class SshEcdsaAlgorithm : ISshPublicKeyAlgorithm
{
	private SshEcdsaAlgorithm()
	{
	}

	/// <summary>Gets <c>ecdsa-sha2-nistp256</c>.</summary>
	/// <value>Signatures over SHA-256.</value>
	public static SshEcdsaAlgorithm NistP256 => throw new NotImplementedException();

	/// <summary>Gets <c>ecdsa-sha2-nistp384</c>.</summary>
	/// <value>Signatures over SHA-384.</value>
	public static SshEcdsaAlgorithm NistP384 => throw new NotImplementedException();

	/// <summary>Gets <c>ecdsa-sha2-nistp521</c>.</summary>
	/// <value>Signatures over SHA-512.</value>
	public static SshEcdsaAlgorithm NistP521 => throw new NotImplementedException();

	/// <inheritdoc />
	public string Name => throw new NotImplementedException();

	/// <inheritdoc />
	public string KeyType => throw new NotImplementedException();

	/// <inheritdoc />
	public SshHostKeyCapabilities Capabilities => throw new NotImplementedException();

	/// <inheritdoc />
	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => throw new NotImplementedException();
}
