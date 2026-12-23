// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// The decision of all the policies together. What is asked for after the login is denied unless a policy allows it,
/// so with no policy everything is refused. A login whose credentials passed is stopped only by a denial. A denial wins,
/// and a policy that fails denies.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshServerAuthorization(IReadOnlyList<ISshAuthorizationPolicy> policies, ILogger logger)
{
	public ValueTask<bool> AllowsLoginAsync(SshAuthenticatedUser user, ISshApprover approver, CancellationToken cancellationToken = default) =>
		DecideAsync(new SshAuthorizationRequest { Kind = SshAuthorizationKind.Login, User = user }, needsGrant: false, approver, cancellationToken);

	public ValueTask<bool> AllowsAsync(SshAuthorizationRequest request, ISshApprover approver, CancellationToken cancellationToken = default) =>
		SshKeyRestrictions.Permits(request.User.KeyOptions, request)
			? DecideAsync(request, needsGrant: true, approver, cancellationToken)
			: ValueTask.FromResult(false);

	/// <summary>Asks the policies alone, about a command that a key sets, which its other attributes do not judge.</summary>
	public ValueTask<bool> AllowsForcedCommandAsync(SshAuthorizationRequest request, ISshApprover approver, CancellationToken cancellationToken = default) =>
		DecideAsync(request, needsGrant: true, approver, cancellationToken);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy that fails denies.")]
	private async ValueTask<bool> DecideAsync(
		SshAuthorizationRequest request,
		bool needsGrant,
		ISshApprover approver,
		CancellationToken cancellationToken)
	{
		bool granted = false;
		bool held = false;

		foreach (ISshAuthorizationPolicy policy in policies)
		{
			try
			{
				SshAuthorizationDecision decision = await policy.AuthorizeAsync(request, cancellationToken).ConfigureAwait(false);

				if (decision is not (SshAuthorizationDecision.Abstain or SshAuthorizationDecision.Allow or SshAuthorizationDecision.RequireApproval))
				{
					return false;
				}

				granted |= decision != SshAuthorizationDecision.Abstain;
				held |= decision == SshAuthorizationDecision.RequireApproval;
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				SshServerLog.PolicyFailed(logger, SshServerTelemetry.ErrorType(exception));

				return false;
			}
		}

		// Only once no policy refuses, so that an approver is not asked about what cannot happen anyway.
		return (granted || !needsGrant)
			&& (!held || (await approver.ApproveAsync(new SshApprovalRequest(request), cancellationToken).ConfigureAwait(false)).Approved);
	}
}
