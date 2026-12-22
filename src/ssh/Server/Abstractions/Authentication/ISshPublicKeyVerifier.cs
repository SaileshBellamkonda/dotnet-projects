// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// Says which keys users can authenticate with.
/// </summary>
/// <remarks>
/// <para>
/// The <c>publickey</c> method checks the signature itself; this only says whether the key may be used. The built-in one
/// reads the <see cref="ISshAuthorizedKeyStore"/>. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4252 section 7.
/// </para>
/// </remarks>
public interface ISshPublicKeyVerifier
{
	/// <summary>Decides about a key of a user.</summary>
	/// <param name="attempt">The user and the key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the answer. An exception fails the request.</returns>
	ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default);
}
