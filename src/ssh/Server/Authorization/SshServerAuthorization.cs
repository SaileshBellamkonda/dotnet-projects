// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// The decision of all the policies together. A login whose credentials passed, and what is asked for after it, is
/// denied unless a policy allows it or holds it for approval, so with no policy everything is refused. A denial wins,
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
		AllowedAsync(new SshAuthorizationRequest { Kind = SshAuthorizationKind.Login, User = user }, approver, cancellationToken);

	public ValueTask<bool> AllowsAsync(SshAuthorizationRequest request, ISshApprover approver, CancellationToken cancellationToken = default) =>
		SshKeyRestrictions.Permits(request.User.KeyOptions, request)
			? AllowedAsync(request, approver, cancellationToken)
			: ValueTask.FromResult(false);

	/// <summary>Asks the policies alone, about a command that a key sets, which its other attributes do not judge.</summary>
	public ValueTask<bool> AllowsForcedCommandAsync(SshAuthorizationRequest request, ISshApprover approver, CancellationToken cancellationToken = default) =>
		AllowedAsync(request, approver, cancellationToken);

	/// <summary>Decides about a request and says why it is not allowed.</summary>
	/// <param name="request">What is asked.</param>
	/// <param name="approver">Who is asked where a policy holds it.</param>
	/// <param name="forced">Whether it is about a command that a key sets, which its other attributes do not judge.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	public ValueTask<SshSessionAttachDecision> JudgeAsync(
		SshAuthorizationRequest request,
		ISshApprover approver,
		bool forced,
		CancellationToken cancellationToken) =>
		forced || SshKeyRestrictions.Permits(request.User.KeyOptions, request)
			? DecideAsync(request, approver, cancellationToken)
			: ValueTask.FromResult(SshSessionAttachDecision.Refused);

	private async ValueTask<bool> AllowedAsync(SshAuthorizationRequest request, ISshApprover approver, CancellationToken cancellationToken) =>
		await DecideAsync(request, approver, cancellationToken).ConfigureAwait(false) == SshSessionAttachDecision.Allowed;

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy that fails denies.")]
	private async ValueTask<SshSessionAttachDecision> DecideAsync(
		SshAuthorizationRequest request,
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
					return SshSessionAttachDecision.Refused;
				}

				granted |= decision != SshAuthorizationDecision.Abstain;
				held |= decision == SshAuthorizationDecision.RequireApproval;
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				SshServerLog.PolicyFailed(logger, SshServerTelemetry.ErrorType(exception));

				return SshSessionAttachDecision.Unavailable;
			}
		}

		// Only once no policy refuses, so that an approver is not asked about what cannot happen anyway.
		if (!granted)
		{
			return SshSessionAttachDecision.Refused;
		}

		return !held || (await approver.ApproveAsync(new SshApprovalRequest(request), cancellationToken).ConfigureAwait(false)).Approved
			? SshSessionAttachDecision.Allowed
			: SshSessionAttachDecision.NotApproved;
	}
}
