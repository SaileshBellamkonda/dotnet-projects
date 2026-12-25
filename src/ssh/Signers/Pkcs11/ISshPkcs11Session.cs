// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// A session on a token. The signer makes one call at a time, so an implementation need not be safe for more.
/// </summary>
/// <remarks>
/// <para>
/// No member returns a private value. A token that was removed fails a call with
/// <see cref="SshKeyFailure.DeviceRemoved"/>.
/// </para>
/// <para>
/// Specification: RFC 8017 section 8.2;
/// <see href="https://docs.oasis-open.org/pkcs11/pkcs11-curr/v2.40/pkcs11-curr-v2.40.html">OASIS PKCS#11
/// Mechanisms v2.40</see>, sections 2.1 and 2.3.
/// </para>
/// </remarks>
public interface ISshPkcs11Session : IDisposable
{
	/// <summary>Finds the key pair of a label through its public object, which needs no login.</summary>
	/// <param name="keyLabel">The label.</param>
	/// <returns>The key, or <see langword="null"/> when the token has none under the label.</returns>
	/// <exception cref="SshKeyException">Thrown when the token cannot be read.</exception>
	SshPkcs11Key? FindKey(string keyLabel);

	/// <summary>Logs the user in.</summary>
	/// <param name="pin">The PIN in UTF-8. It is not kept.</param>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.WrongPin"/> when the token refuses it. The call is not repeated.
	/// </exception>
	void Login(ReadOnlySpan<byte> pin);

	/// <summary>Signs with the private key of a pair.</summary>
	/// <param name="key">The key, from <see cref="FindKey"/>.</param>
	/// <param name="algorithm">The signature algorithm, which fixes the hash.</param>
	/// <param name="data">The data, not yet hashed.</param>
	/// <returns>
	/// The token's signature: the PKCS #1 v1.5 value for RSA; for ECDSA r followed by s, each as long as the curve's
	/// order.
	/// </returns>
	/// <exception cref="SshKeyException">Thrown when the token cannot sign.</exception>
	byte[] Sign(SshPkcs11Key key, string algorithm, ReadOnlySpan<byte> data);
}
