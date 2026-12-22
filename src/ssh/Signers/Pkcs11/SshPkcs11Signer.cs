// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// Signs with a key pair on a PKCS#11 token. The private key never leaves the token.
/// </summary>
/// <remarks>
/// <para>
/// The public key is read when the signer is opened. The first signature asks for the PIN and logs in; a removed token
/// ends the session, so the signature after it asks again. Calls on the session are made one at a time, and a wrong PIN
/// is not tried again unasked.
/// </para>
/// <para>
/// An RSA key signs <c>rsa-sha2-512</c> and <c>rsa-sha2-256</c>, never <c>ssh-rsa</c>; an ECDSA key signs the name of
/// its curve, with the token's r and s written as two mpint values.
/// </para>
/// <para>
/// Specification: RFC 5656 section 3.1.2; RFC 4251 section 5;
/// <see href="https://docs.oasis-open.org/pkcs11/pkcs11-curr/v3.0/pkcs11-curr-v3.0.html">OASIS PKCS#11 Mechanisms
/// v3.0</see>, section 2.3.1.
/// </para>
/// </remarks>
public sealed class SshPkcs11Signer : ISshSigner, IDisposable
{
	private SshPkcs11Signer() => throw new NotImplementedException();

	/// <inheritdoc />
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public SshPublicKey PublicKey => throw new NotImplementedException();
#pragma warning restore CA1065

	/// <inheritdoc />
	public IReadOnlyList<string> Algorithms { get; } = [];

	/// <summary>Loads the module, opens a session on the token and reads the public key.</summary>
	/// <param name="options">The module, token and key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the signer, which the caller disposes.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.DeviceUnavailable"/>, naming the module path, when the module or the token
	/// cannot be had, and with <see cref="SshKeyFailure.KeyNotFound"/>, naming the label, when the token has no such key.
	/// </exception>
	public static ValueTask<SshPkcs11Signer> OpenAsync(SshPkcs11SignerOptions options, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc />
	/// <exception cref="SshKeyException">
	/// Thrown, with a message that names the key label and the module path, with
	/// <see cref="SshKeyFailure.AlgorithmNotSupported"/> before the token is used, with
	/// <see cref="SshKeyFailure.Passphrase"/> when no PIN is given, with <see cref="SshKeyFailure.WrongPin"/> when the token
	/// refuses it, with <see cref="SshKeyFailure.DeviceRemoved"/> when the token is gone and with
	/// <see cref="SshKeyFailure.Malformed"/> when the token's signature does not have the size of its key's.
	/// </exception>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Closes the session and unloads the module.</summary>
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public void Dispose() => throw new NotImplementedException();
#pragma warning restore CA1065
}
