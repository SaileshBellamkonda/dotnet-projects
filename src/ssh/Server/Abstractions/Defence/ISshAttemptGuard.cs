// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authentication;

namespace GoldBull.Ssh.Server.Defence;

/// <summary>
/// Counts failed authentication and locks out where there is too much of it.
/// </summary>
/// <remarks>
/// <para>
/// The built-in one keeps its state in memory; another can share it between servers. An instance is safe to use from
/// several threads at once, and its state is bounded however many addresses and names are tried. The bound drops other
/// entries before a locked one, so filling the guard does not lift a lockout.
/// </para>
/// <para>
/// A success does not clear the failures of a source, or one good credential would let it go on guessing others. An
/// IPv4-mapped IPv6 address is given to the guard, and counted, as its IPv4 address. Windows of time are measured with
/// the <see cref="TimeProvider"/> of the container.
/// </para>
/// <para>
/// Specification: RFC 4252 section 4.
/// </para>
/// </remarks>
public interface ISshAttemptGuard
{
	/// <summary>Says whether a connection or an attempt goes on. It is asked at accept and before each attempt.</summary>
	/// <param name="attempt">What is known: the address alone at accept.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the verdict. An exception refuses.</returns>
	ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default);

	/// <summary>Records how an authentication request ended, public key queries included.</summary>
	/// <param name="attempt">The request.</param>
	/// <param name="outcome">
	/// <see cref="SshServerAuthenticationDecision.Rejected"/> counts as a failure, of a query too.
	/// <see cref="SshServerAuthenticationDecision.Answered"/>, such as a query for a key that would do, and
	/// <see cref="SshServerAuthenticationDecision.Accepted"/> do not.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is recorded.</returns>
	ValueTask RecordAsync(SshAuthenticationAttempt attempt, SshServerAuthenticationDecision outcome, CancellationToken cancellationToken = default);
}
