// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// Decides whether a connection goes on with a host key nothing is known about.
/// </summary>
/// <remarks>
/// <para>
/// It is asked only when the <see cref="ISshHostKeyVerifier"/> answers <see cref="SshHostKeyDecision.Unknown"/>, so it
/// never accepts a changed, revoked or rejected key. Without a policy an unknown key is refused. The libraries do not
/// store an accepted key; a policy that wants to remember it adds it to the <see cref="ISshKnownHostStore"/>.
/// </para>
/// <para>
/// An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4251 section 4.1.
/// </para>
/// </remarks>
public interface ISshUnknownHostKeyPolicy
{
	/// <summary>Decides on one unknown key.</summary>
	/// <param name="context">The server and the key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> to go on. An exception refuses the key.
	/// </returns>
	ValueTask<bool> AcceptAsync(SshHostKeyContext context, CancellationToken cancellationToken = default);
}
