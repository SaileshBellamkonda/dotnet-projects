// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// Gives the secret that unlocks a key: the passphrase of an encrypted private key file or the PIN of a token.
/// </summary>
/// <remarks>
/// <para>
/// The libraries ask each time they need the secret, also again for a token that was removed. They do not ask a second
/// time after a wrong answer: a wrong passphrase fails the read with <see cref="SshKeyFailure.Passphrase"/> and a wrong
/// PIN with <see cref="SshKeyFailure.WrongPin"/>, and the caller decides whether to try again. A secret is never logged.
/// </para>
/// <para>
/// An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSecretProvider
{
	/// <summary>Gives one secret.</summary>
	/// <param name="request">What the secret is for.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the secret in an array of its own, or <see langword="null"/> when
	/// there is none to give, which fails the operation that asked. The array passes to the caller, which overwrites it
	/// with zeros once it has used it, so a provider returns a copy of anything it keeps.
	/// </returns>
	ValueTask<char[]?> GetSecretAsync(SshSecretRequest request, CancellationToken cancellationToken = default);
}
