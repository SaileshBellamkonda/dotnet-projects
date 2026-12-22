// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// Decides who may watch which session.
/// </summary>
/// <remarks>
/// <para>
/// It is asked after the authorizer allowed the action. Without a policy every watch is refused, and so is one whose
/// decision throws.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSessionWatchPolicy
{
	/// <summary>Decides one watch.</summary>
	/// <param name="principal">Who asks to watch.</param>
	/// <param name="session">The session to watch.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision.</returns>
	ValueTask<SshSessionWatchDecision> DecideAsync(SshAdminPrincipal principal, SshServerConnectionInfo session, CancellationToken cancellationToken = default);
}
