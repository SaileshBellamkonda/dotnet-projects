// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Judges a decision made in a chat service, for the callback that has verified who sent it.</summary>
/// <param name="options">Which chat services may decide, from which tenants and for which task hubs.</param>
/// <param name="meterFactory">Creates the meter that counts the refusals.</param>
/// <param name="logger">Records the refusals, by id only.</param>
/// <remarks>
/// <para>
/// The mapped principal becomes the caller of the request and the hub of the card its <c>taskHub</c> route value. From
/// there the decide policy and <see cref="WorkflowApprovalService"/> judge it as they judge a caller of the decision
/// route. Every doubt refuses, and a refusal offers nothing to the store.
/// </para>
/// <para>
/// The policy is decided with <see cref="IAuthorizationService"/>: the policy evaluator would authenticate the scheme the
/// policy names again and replace the principal.
/// </para>
/// </remarks>
internal sealed partial class WorkflowChatApprovalService(
	WorkflowChatApprovalOptions options,
	IMeterFactory meterFactory,
	ILogger<WorkflowChatApprovalService> logger)
{
	/// <summary>The name of the meter of the API.</summary>
	public const string METER_NAME = "GoldBull.Workflow.Api";

	private readonly Counter<long> _refused = meterFactory.Create(METER_NAME).CreateCounter<long>("workflow.api.chat.decision.refused");

	/// <summary>Decides an approval as the chat user, if they may.</summary>
	/// <param name="context">The callback request, whose caller and route values this sets. One decision per request.</param>
	/// <param name="identity">The chat user, taken from a payload whose signature or token was verified.</param>
	/// <param name="card">The value of the button, which proves nothing about the approval or the user.</param>
	/// <param name="reason">The reason the user gave, if any.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task completing with what became of the decision.</returns>
	/// <remarks>An exception of the mapper, an authorizer or the store fails the request.</remarks>
	public async Task<WorkflowChatDecision> DecideAsync(
		HttpContext context,
		WorkflowChatIdentity identity,
		WorkflowChatCardValue card,
		string? reason,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(identity);
		ArgumentNullException.ThrowIfNull(card);

		// First of all, so that nobody outside the allowed tenants and hubs reaches the code of the host.
		if (options.For(identity.Provider) is not { } provider
			|| !provider.AllowsTenant(identity.TenantId)
			|| !provider.AllowsTaskHub(card.TaskHub))
		{
			return Refuse(identity, card, "the tenant or the task hub is not allowed");
		}

		if (context.RequestServices.GetService<IWorkflowChatUserMapper>() is not { } mapper || string.IsNullOrWhiteSpace(identity.UserId))
		{
			return NotLinked(identity, card, "there is no user mapper or no user id");
		}

		ClaimsPrincipal? principal = await mapper.MapAsync(identity, card.TaskHub, cancellationToken).ConfigureAwait(false);

		// An API key can never decide over REST, so it cannot here.
		if (principal?.Identity is not { IsAuthenticated: true } || WorkflowApiKeyClaims.TryRead(principal, out _))
		{
			return NotLinked(identity, card, "the mapper gave no authenticated user");
		}

		context.User = principal;
		context.Request.RouteValues["taskHub"] = card.TaskHub;
		WorkflowNameAccess.Forget(context);

		// Asked here too, because a disabled authorization asks for nothing and a chat decision is never anonymous.
		string? decidedBy = WorkflowApprovalService.GetDecider(context);
		if (string.IsNullOrWhiteSpace(decidedBy))
		{
			return NotLinked(identity, card, "the user has no approver id");
		}

		// The request is the resource: without it the hub and the decider requirements cannot succeed.
		AuthorizationResult authorization = await context.RequestServices.GetRequiredService<IAuthorizationService>()
			.AuthorizeAsync(principal, context, WorkflowApiPolicies.APPROVALS_DECIDE).ConfigureAwait(false);
		if (!authorization.Succeeded)
		{
			return Refuse(identity, card, "the decide policy refused the user");
		}

		if (context.ResolveApprovals(card.TaskHub) is not { } approvals
			|| await WorkflowApprovalService.FindForCallerAsync(context, card.TaskHub, approvals, card.ApprovalId, cancellationToken).ConfigureAwait(false) is not { } approval)
		{
			return Refuse(identity, card, "there is no such approval for the user");
		}

		if (WorkflowApprovalService.LacksRequiredReason(card.Decision, reason))
		{
			// An approval that is over says so rather than asking for a reason nobody will read.
			return new WorkflowChatDecision(
				approval.Status switch
				{
					WorkflowApprovalStatus.Pending => WorkflowChatDecisionOutcome.ReasonRequired,
					WorkflowApprovalStatus.TimedOut => WorkflowChatDecisionOutcome.Expired,
					_ => WorkflowChatDecisionOutcome.AlreadyDecided,
				},
				approval);
		}

		WorkflowApprovalResolveResult result = await WorkflowApprovalService.ResolveAsync(
			context, card.TaskHub, approvals, card.ApprovalId, new ApprovalResult(card.Decision, reason), decidedBy, cancellationToken).ConfigureAwait(false);

		return result switch
		{
			WorkflowApprovalResolveResult.Accepted => new WorkflowChatDecision(WorkflowChatDecisionOutcome.Accepted, approval),
			WorkflowApprovalResolveResult.AlreadyResolved => new WorkflowChatDecision(WorkflowChatDecisionOutcome.AlreadyDecided, approval),
			WorkflowApprovalResolveResult.Expired => new WorkflowChatDecision(WorkflowChatDecisionOutcome.Expired, approval),
			_ => Refuse(identity, card, "the store did not take the decision"),
		};
	}

	/// <summary>Refuses a decision, and records it, for a rule of one chat service that the callback applies itself.</summary>
	/// <param name="identity">The chat user.</param>
	/// <param name="card">The value of the button.</param>
	/// <param name="cause">Why, for the log. A fixed text.</param>
	/// <returns>The refusal.</returns>
	public WorkflowChatDecision Refuse(WorkflowChatIdentity identity, WorkflowChatCardValue card, string cause)
		=> Record(identity, card, cause, WorkflowChatDecisionOutcome.Refused);

	private WorkflowChatDecision NotLinked(WorkflowChatIdentity identity, WorkflowChatCardValue card, string cause)
		=> Record(identity, card, cause, WorkflowChatDecisionOutcome.NotLinked);

	private WorkflowChatDecision Record(WorkflowChatIdentity identity, WorkflowChatCardValue card, string cause, WorkflowChatDecisionOutcome outcome)
	{
		LogRefused(logger, cause, identity.Provider, identity.TenantId, identity.UserId, card.TaskHub, card.ApprovalId);
		_refused.Add(1, new KeyValuePair<string, object?>("provider", identity.Provider.ToString()), new KeyValuePair<string, object?>("outcome", outcome.ToString()));
		return new WorkflowChatDecision(outcome);
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "A chat decision was refused because {Cause}: {Provider} tenant '{TenantId}', user '{UserId}', task hub '{TaskHub}', approval '{ApprovalId}'.")]
	private static partial void LogRefused(ILogger logger, string cause, WorkflowChatProvider provider, string tenantId, string userId, string taskHub, string approvalId);
}
