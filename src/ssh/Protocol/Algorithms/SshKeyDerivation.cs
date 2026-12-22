// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>Derives the IVs and the keys of a connection from the outcome of a key exchange.</summary>
/// <remarks>Specification: RFC 4253 section 7.2.</remarks>
public sealed class SshKeyDerivation : ISshKeyDerivation
{
	/// <inheritdoc />
	public void DeriveKey(
		ISshHash hash,
		ReadOnlySpan<byte> encodedSharedSecret,
		ReadOnlySpan<byte> exchangeHash,
		SshKeyPurpose purpose,
		ReadOnlySpan<byte> sessionId,
		Span<byte> destination) => throw new NotImplementedException();
}
