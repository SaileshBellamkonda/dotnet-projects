// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// Gives the PIN of a token when the signer has to log in.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshPkcs11PinProvider
{
	/// <summary>Gets the PIN.</summary>
	/// <param name="request">What it is for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the PIN in an array of its own, which the signer clears after the
	/// login, or <see langword="null"/> to give none, which fails the signature with
	/// <see cref="SshKeyFailure.Passphrase"/>.
	/// </returns>
	ValueTask<char[]?> GetPinAsync(SshPkcs11PinRequest request, CancellationToken cancellationToken = default);
}
