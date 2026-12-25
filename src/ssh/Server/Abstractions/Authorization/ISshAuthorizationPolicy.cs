// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// Decides whether an authenticated user may log in and what that user may do. What no policy allows is denied.
/// </summary>
/// <remarks>
/// <para>
/// Every registered policy is asked. A <see cref="SshAuthorizationDecision.Deny"/> wins over everything, then
/// <see cref="SshAuthorizationDecision.RequireApproval"/> over <see cref="SshAuthorizationDecision.Allow"/>; a request
/// is carried out only when at least one policy allows it, or an approver accepts it, and none denies it. A policy that
/// throws or does not answer denies. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// The targets and listeners of the forwarding the server runs are decided by <see cref="ISshForwardingPolicy"/> and by
/// the restrictions of the key, and are not asked here, so a policy of this kind that denies does not stop them. A
/// channel or request of those names that a handler of a consumer takes is asked here.
/// </para>
/// <para>
/// Specification: RFC 4251 section 9.4.3; RFC 4254 sections 4, 5 and 6.
/// </para>
/// </remarks>
public interface ISshAuthorizationPolicy
{
	/// <summary>Decides about one thing a user asks for.</summary>
	/// <param name="request">The user and what is asked for. It is not used after the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision.</returns>
	ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default);
}
