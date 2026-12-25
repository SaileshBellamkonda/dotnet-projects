// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// Derives the IVs and keys of a connection from the result of a key exchange.
/// </summary>
/// <remarks>
/// <para>
/// A host has one implementation. An implementation is safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.2.
/// </para>
/// </remarks>
public interface ISshKeyDerivation
{
	/// <summary>Derives one IV or key.</summary>
	/// <param name="hash">The hash of the key exchange method that was used.</param>
	/// <param name="encodedSharedSecret">The shared secret, encoded as the key exchange method declares.</param>
	/// <param name="exchangeHash">The exchange hash of this key exchange.</param>
	/// <param name="purpose">Which IV or key is wanted.</param>
	/// <param name="sessionId">The session identifier.</param>
	/// <param name="destination">
	/// Receives the key; its length is the length wanted, which can be longer than a digest. The caller owns it and
	/// zeroes it after use.
	/// </param>
	/// <remarks>
	/// No input is kept after the call returns, and temporary copies of the secret and of key material are zeroed
	/// before it returns. The secret is given to <see cref="ISshHash.CreateIncremental"/> where it is, not joined with the
	/// other inputs into a buffer.
	/// </remarks>
	void DeriveKey(
		ISshHash hash,
		ReadOnlySpan<byte> encodedSharedSecret,
		ReadOnlySpan<byte> exchangeHash,
		SshKeyPurpose purpose,
		ReadOnlySpan<byte> sessionId,
		Span<byte> destination);
}
