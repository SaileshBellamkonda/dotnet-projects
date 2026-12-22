// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The RSA signature algorithms with SHA-2. They sign with keys of the type <c>ssh-rsa</c>.</summary>
/// <remarks>Specification: RFC 8332 section 3.</remarks>
public sealed class SshRsaAlgorithm : ISshPublicKeyAlgorithm
{
	private SshRsaAlgorithm()
	{
	}

	/// <summary>Gets <c>rsa-sha2-256</c>.</summary>
	/// <value>RSASSA-PKCS1-v1_5 with SHA-256.</value>
	public static SshRsaAlgorithm Sha256 => throw new NotImplementedException();

	/// <summary>Gets <c>rsa-sha2-512</c>.</summary>
	/// <value>RSASSA-PKCS1-v1_5 with SHA-512.</value>
	public static SshRsaAlgorithm Sha512 => throw new NotImplementedException();

	/// <inheritdoc />
	public string Name => throw new NotImplementedException();

	/// <inheritdoc />
	public string KeyType => throw new NotImplementedException();

	/// <inheritdoc />
	public SshHostKeyCapabilities Capabilities => throw new NotImplementedException();

	/// <inheritdoc />
	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => throw new NotImplementedException();
}
