// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Keys;

/// <summary>
/// A kind of key: the form of its public blob, of its fingerprint input and of its private key.
/// </summary>
/// <remarks>
/// <para>
/// A consumer adds a key type by implementing this contract, a <see cref="Algorithms.ISshPublicKeyAlgorithm"/> that
/// verifies its signatures and, to sign, an <see cref="ISshSigner"/>. A key file or a blob of a type that is not
/// registered is refused as unsupported.
/// </para>
/// <para>
/// An instance is shared and safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.6; RFC 9987 section 5.2.
/// </para>
/// </remarks>
public interface ISshKeyType
{
	/// <summary>Gets the key type name the public blob starts with.</summary>
	/// <value>For example <c>ssh-rsa</c>. It does not change.</value>
	string Name { get; }

	/// <summary>Checks that a blob is a well formed public key of this type.</summary>
	/// <param name="blob">The complete blob. It is untrusted input and is not used after the call returns.</param>
	/// <returns>
	/// <see langword="true"/> when the whole blob is one key of this type that is acceptable; otherwise
	/// <see langword="false"/>.
	/// </returns>
	bool IsValidPublicKey(ReadOnlySpan<byte> blob);

	/// <summary>Gets the bytes a fingerprint of a key is the digest of.</summary>
	/// <param name="publicKey">A valid public key of this type.</param>
	/// <returns>
	/// The blob for most types. The memory is never written afterwards, so the caller can keep it.
	/// </returns>
	/// <remarks>
	/// Specification: RFC 4716 section 4; RFC 6594 section 4.1.
	/// </remarks>
	ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey);

	/// <summary>Reads a private key from a PKCS#8 PrivateKeyInfo, DER encoded and already decrypted.</summary>
	/// <param name="privateKeyInfo">
	/// The structure. It is secret and is not used after the call returns. The library decrypts an encrypted key file
	/// with the passphrase of the <see cref="ISshSecretProvider"/> before it calls this.
	/// </param>
	/// <returns>
	/// The key, which the caller owns and disposes, or <see langword="null"/> when the structure is sound and holds a key
	/// of another algorithm, so that the next key type is asked. That is not a failure.
	/// </returns>
	/// <exception cref="SshKeyException">
	/// Thrown for every failure: <see cref="SshKeyFailure.Malformed"/> when the input is damaged and
	/// <see cref="SshKeyFailure.Unsupported"/> when it holds a key of this type that cannot be used.
	/// </exception>
	/// <remarks>
	/// Specification: RFC 7468 sections 10 and 11.
	/// </remarks>
	ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo);

	/// <summary>Reads a private key from the fields that follow the key type name in the agent protocol.</summary>
	/// <param name="data">
	/// The fields, followed by whatever comes after them in the message. It is secret and is not used after the call
	/// returns.
	/// </param>
	/// <param name="bytesRead">Receives the number of bytes the fields of the key take.</param>
	/// <returns>The key, which the caller owns and disposes.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown for every failure: <see cref="SshKeyFailure.Malformed"/> when the input is damaged and
	/// <see cref="SshKeyFailure.Unsupported"/> when it holds a key of this type that cannot be used.
	/// </exception>
	/// <remarks>
	/// Specification: RFC 9987 section 5.2.
	/// </remarks>
	ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead);
}
