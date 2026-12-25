// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// A public key algorithm, used for host keys and for user keys: the check of its signatures and what its keys can
/// do.
/// </summary>
/// <remarks>
/// <para>
/// Signing is not part of this contract, because a signer holds the private key and can be slow or in hardware.
/// Whether a key is trusted is not decided here either; this contract only checks the mathematics.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 6.6 and 7.1.
/// </para>
/// </remarks>
public interface ISshPublicKeyAlgorithm : ISshAlgorithm
{
	/// <summary>Gets the key type name the algorithm's public key blobs start with.</summary>
	/// <value>For example <c>ssh-rsa</c> for both RSA algorithms of RFC 8332.</value>
	string KeyType { get; }

	/// <summary>Gets what the algorithm can do as a host key algorithm.</summary>
	/// <value>At least one capability.</value>
	SshHostKeyCapabilities Capabilities { get; }

	/// <summary>Verifies a signature.</summary>
	/// <param name="publicKey">The key, whose type is <see cref="KeyType"/>. It is untrusted input.</param>
	/// <param name="data">The data that was signed; the algorithm applies its own hash.</param>
	/// <param name="signature">The whole signature blob as it travels, algorithm name included. It is untrusted input.</param>
	/// <returns>
	/// <see langword="true"/> when the signature is valid. <see langword="false"/> when it is not, and also when the
	/// key or the signature is malformed or too weak to accept.
	/// </returns>
	bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature);
}
