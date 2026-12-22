// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The key type <c>ssh-rsa</c>. The signature algorithms that use its keys sign with SHA-2.</summary>
/// <remarks>
/// <para>
/// Keys of 2048 to 16384 bits are accepted; the size is read from the blob before any RSA operation.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.6 for the key type. The accepted size range is a GoldBull design choice.
/// </para>
/// </remarks>
public sealed class SshRsaKeyType : ISshKeyType, ISshKeyGenerator
{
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
