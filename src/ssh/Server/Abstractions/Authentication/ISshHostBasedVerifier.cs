// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// Says which users of which client hosts can authenticate as which users.
/// </summary>
/// <remarks>
/// <para>
/// The <c>hostbased</c> method checks the signature itself. This checks that the key belongs to the named host, that the
/// host's user may log in and, where wanted, that the address matches the host name. Without a verifier nothing is
/// admitted. How long an answer takes can tell a client whether a user exists, and the server does not even it out: an
/// implementation takes as long for an unknown user as for one it does not admit. An instance is safe to use from
/// several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4252 section 9.
/// </para>
/// </remarks>
public interface ISshHostBasedVerifier
{
	/// <summary>Decides about a host-based request.</summary>
	/// <param name="attempt">The users, the client host and its key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> to admit.</returns>
	ValueTask<bool> VerifyAsync(SshHostBasedAttempt attempt, CancellationToken cancellationToken = default);
}
