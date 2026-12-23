// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// Checks and changes passwords.
/// </summary>
/// <remarks>
/// <para>
/// Passwords are prepared as RFC 4013 says before they arrive. How long an answer takes can tell a client whether a
/// user exists, and the server does not even it out: an implementation spends the same work on an unknown user as on a
/// wrong password. It keeps no copy of a password and logs none. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4252 section 8; RFC 4013 section 2.
/// </para>
/// </remarks>
public interface ISshPasswordVerifier
{
	/// <summary>Checks a password.</summary>
	/// <param name="attempt">The user and the password.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the outcome. <see cref="SshPasswordStatus.ChangeRequired"/> says
	/// that the password is right and expired, which does not authenticate.
	/// </returns>
	ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default);

	/// <summary>Changes a password.</summary>
	/// <param name="attempt">The user and the old password.</param>
	/// <param name="newPassword">The new password. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see cref="SshPasswordStatus.Accepted"/> when the password was
	/// changed, <see cref="SshPasswordStatus.ChangeRequired"/> when the new one is not acceptable, or
	/// <see cref="SshPasswordStatus.Rejected"/> when nothing was changed, also when changes are not permitted.
	/// </returns>
	ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default);
}
