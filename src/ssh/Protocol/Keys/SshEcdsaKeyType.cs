// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The ECDSA key types on the NIST curves.</summary>
/// <remarks>Specification: RFC 5656 sections 3.1, 6.2 and 10.1.</remarks>
public sealed class SshEcdsaKeyType : ISshKeyType, ISshKeyGenerator
{
	private SshEcdsaKeyType()
	{
	}

	/// <summary>Gets <c>ecdsa-sha2-nistp256</c>.</summary>
	/// <value>Keys on nistp256.</value>
	public static SshEcdsaKeyType NistP256 => throw new NotImplementedException();

	/// <summary>Gets <c>ecdsa-sha2-nistp384</c>.</summary>
	/// <value>Keys on nistp384.</value>
	public static SshEcdsaKeyType NistP384 => throw new NotImplementedException();

	/// <summary>Gets <c>ecdsa-sha2-nistp521</c>.</summary>
	/// <value>Keys on nistp521.</value>
	public static SshEcdsaKeyType NistP521 => throw new NotImplementedException();

	/// <inheritdoc />
	public string Name => throw new NotImplementedException();

	/// <inheritdoc />
	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => throw new NotImplementedException();

	/// <inheritdoc />
	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey) => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead) => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshPrivateKey Generate(int? size = null) => throw new NotImplementedException();
}
