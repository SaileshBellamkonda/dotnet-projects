// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Defence;

/// <summary>
/// Counts failed authentication and locks out where there is too much of it.
/// </summary>
/// <remarks>
/// <para>
/// The built-in one keeps its state in memory; another can share it between servers. An instance is safe to use from
/// several threads at once, and its state is bounded however many addresses and names are tried.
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

	/// <summary>Records how an attempt ended. Public key queries are not attempts.</summary>
	/// <param name="attempt">The attempt.</param>
	/// <param name="succeeded">Whether the method passed.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is recorded.</returns>
	ValueTask RecordAsync(SshAuthenticationAttempt attempt, bool succeeded, CancellationToken cancellationToken = default);
}
