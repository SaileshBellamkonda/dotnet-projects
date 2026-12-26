// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>Says whether an account that proved who it is may log in.</summary>
/// <remarks>
/// <para>
/// It is asked before a login is reported as successful. A failure of it refuses the login. An implementation is safe to
/// call from several threads at once.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshAccountPolicy
{
	/// <summary>Looks for a reason to refuse a login.</summary>
	/// <param name="user">The user, whose <see cref="SshAuthenticatedUser.Account"/> is set.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="null"/> to allow the login, or else a reason that
	/// does not change from login to login and holds no secret, for the audit trail.
	/// </returns>
	ValueTask<string?> FindRefusalAsync(SshAuthenticatedUser user, CancellationToken cancellationToken = default);
}
