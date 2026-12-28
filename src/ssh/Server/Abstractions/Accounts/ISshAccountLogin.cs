// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>The login of one connection to an operating system account, from its first request to its end.</summary>
/// <remarks>
/// <para>
/// The <c>password</c> method of such a server checks a password here, whatever verifier is registered. Every login is
/// admitted here, by any method, before the client is told of its success. A failure of either call refuses. What an
/// admitted login opened, such as a session of the system, is closed when it is disposed of.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshAccountLogin : ISshPasswordVerifier, IAsyncDisposable
{
	/// <summary>Waits for what a check of a password needs, such as a free place, before the check.</summary>
	/// <param name="client">The address of the client, or <see langword="null"/> when there is none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the check can run at once.</returns>
	/// <remarks>
	/// The minimum time of a refusal is counted from its completion, so that a wait does not take it up. Nothing waits by
	/// default.
	/// </remarks>
	ValueTask PrepareAsync(EndPoint? client, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	/// <summary>Admits a user whose credentials passed, or looks for a reason to refuse.</summary>
	/// <param name="user">The user, whose <see cref="SshAuthenticatedUser.Account"/> is set.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="null"/> to allow the login, or else a reason that
	/// does not change from login to login and holds no secret, for the audit trail.
	/// </returns>
	ValueTask<string?> FindRefusalAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default);

	/// <summary>Starts the process that runs the programs of the admitted account.</summary>
	/// <param name="user">The user who was admitted.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the process. It is asked for once for a login.</returns>
	/// <exception cref="IOException">Thrown when the process cannot be started.</exception>
	/// <exception cref="NotSupportedException">Thrown by default: such a login runs no program.</exception>
	/// <remarks>A server with operating system accounts runs programs nowhere else.</remarks>
	ValueTask<SshAccountProcess> StartProcessAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("This login starts no process of the account.");
}
