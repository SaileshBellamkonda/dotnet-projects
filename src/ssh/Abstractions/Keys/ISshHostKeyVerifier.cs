// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// Decides whether a host key belongs to the server a client connects to.
/// </summary>
/// <remarks>
/// <para>
/// A client has one verifier. It is asked after the server's signature has been checked and before the new keys are
/// used or anything about the user is sent. A verifier that throws or is cancelled refuses the key. No implementation
/// of the libraries trusts an unknown key unless the caller has said so.
/// </para>
/// <para>
/// A connection that is kept for use again has it asked once more about the keys it trusted, with
/// <see cref="SshHostKeyContext.IsReExchange"/> set, before each further use. A key that is then
/// <see cref="SshHostKeyDecision.Revoked"/> or <see cref="SshHostKeyDecision.Rejected"/> ends the connection, and a
/// verifier that throws then keeps the connection from being used.
/// </para>
/// <para>
/// An implementation is safe to call for several connections at once.
/// </para>
/// <para>
/// Specification: RFC 4251 sections 4.1 and 9.3.4.
/// </para>
/// </remarks>
public interface ISshHostKeyVerifier
{
	/// <summary>Decides on a host key.</summary>
	/// <param name="context">The server, the key and the circumstances.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision.</returns>
	ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default);
}
