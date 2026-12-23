// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Maps the approval endpoints onto a task-hub-scoped route group: listing, reading and deciding the approvals
/// workflows wait for.
/// </summary>
/// <remarks>
/// <strong>Every route is limited to the caller's approval groups</strong>, as <see cref="IWorkflowApprovalAuthorizer"/>
/// gives them. An approval outside them answers exactly as one that does not exist does: <c>404</c>, and no row in a
/// list. With no authorizer registered every caller is in no group.
/// <para>
/// A hub whose store does not implement <see cref="IWorkflowApprovalStore"/> answers <c>501</c>; the hub is checked
/// first, so an unknown one is <c>404</c>.
/// </para>
/// </remarks>
internal static class WorkflowApprovalEndpoints
{
	/// <summary>Maps every approval endpoint under the task-hub group.</summary>
	/// <param name="group">The <c>{taskHub}</c>-scoped route group.</param>
	/// <returns>The group, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
	public static RouteGroupBuilder MapWorkflowApprovalEndpoints(this RouteGroupBuilder group)
	{
		ArgumentNullException.ThrowIfNull(group);

		group.MapApprovalList();
		group.MapApprovalRead();
		group.MapApprovalDecision();

		return group;
	}

	private static void MapApprovalList(this RouteGroupBuilder group)
		=> group.MapGet("/approvals", static async Task<Results<Ok<WorkflowApprovalPageResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string[]? groupName,
				string? instanceId,
				WorkflowApprovalStatus[]? status,
				int? pageSize,
				string? continuationToken,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveApprovals(taskHub) is not { } approvals)
				{
					return context.LacksApprovalStore(taskHub) ? ApprovalFacetUnavailable() : TypedResults.NotFound();
				}

				// A number binds to an enum whether or not it names a member.
				if (status is not null && !Array.TrueForAll(status, static value => Enum.IsDefined(value)))
				{
					return TypedResults.Problem("Unknown approval status.", statusCode: StatusCodes.Status400BadRequest);
				}

				// A store that does not apply name patterns would list every approval, so a restricted caller is refused.
				(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
				if (!canServe)
				{
					return WorkflowEndpoints.NameFilteringUnavailable();
				}

				IReadOnlyList<string> groups = await ReadCallerGroupsAsync(context, taskHub, cancellationToken).ConfigureAwait(false);

				// A requested group only ever narrows the caller's own.
				IReadOnlyList<string> wanted = groupName is { Length: > 0 }
					? [.. groups.Where(name => groupName.Contains(name, StringComparer.OrdinalIgnoreCase))]
					: groups;

				if (wanted.Count == 0)
				{
					return TypedResults.Ok(new WorkflowApprovalPageResponse { Approvals = [] });
				}

				WorkflowApprovalQueryResult result;
				try
				{
					// The store filters by group before it pages, so neither a page nor its token reflects another group's approvals.
					result = await approvals.QueryApprovalsAsync(
						new WorkflowApprovalQuery
						{
							GroupNames = wanted,
							InstanceId = instanceId,
							Statuses = status is { Length: > 0 } ? status : null,
							PageSize = WorkflowEndpoints.ClampPageSize(pageSize),
							ContinuationToken = continuationToken,
							AllowedNamePatterns = allowedNamePatterns,
						},
						cancellationToken).ConfigureAwait(false);
				}
				catch (WorkflowStoreException exception) when (!string.IsNullOrEmpty(continuationToken) && exception is not TransientWorkflowStoreException)
				{
					// A token the store did not issue is the request's fault. The store's own message is not passed on.
					return TypedResults.Problem("The continuation token is not valid.", statusCode: StatusCodes.Status400BadRequest);
				}

				return TypedResults.Ok(new WorkflowApprovalPageResponse
				{
					// Checked again, so that a provider which ignored the filter cannot show another group's approval.
					Approvals = [.. result.Approvals.Where(approval => IsAmong(wanted, approval)).Select(WorkflowApprovalResponse.From)],
					ContinuationToken = result.ContinuationToken,
				});
			})
			.WithName("ListApprovals")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Lists the approvals of the caller's approval groups, oldest request first.")
			.RequireAuthorization(WorkflowApiPolicies.APPROVALS_READ);

	private static void MapApprovalRead(this RouteGroupBuilder group)
		=> group.MapGet("/approvals/{approvalId}", static async Task<Results<Ok<WorkflowApprovalResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string approvalId,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveApprovals(taskHub) is not { } approvals)
				{
					return context.LacksApprovalStore(taskHub) ? ApprovalFacetUnavailable() : TypedResults.NotFound();
				}

				WorkflowApproval? approval = await FindForCallerAsync(context, taskHub, approvals, approvalId, cancellationToken).ConfigureAwait(false);
				return approval is null ? TypedResults.NotFound() : TypedResults.Ok(WorkflowApprovalResponse.From(approval));
			})
			.WithName("GetApproval")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Reads one approval of the caller's approval groups.")
			.RequireAuthorization(WorkflowApiPolicies.APPROVALS_READ);

	private static void MapApprovalDecision(this RouteGroupBuilder group)
		=> group.MapPost("/approvals/{approvalId}/decision", static async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string approvalId,
				DecideApprovalRequest request,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveApprovals(taskHub) is not { } approvals)
				{
					return context.LacksApprovalStore(taskHub) ? ApprovalFacetUnavailable() : TypedResults.NotFound();
				}

				// TimeOut is not a decision a person makes: only the engine records one, at the approval's expiry.
				if (request?.Decision is not { } decision || decision is not (ApprovalDecision.Approve or ApprovalDecision.Deny))
				{
					return TypedResults.Problem(
						$"Decision must be '{nameof(ApprovalDecision.Approve)}' or '{nameof(ApprovalDecision.Deny)}'.",
						statusCode: StatusCodes.Status400BadRequest);
				}

				if (decision == ApprovalDecision.Deny && string.IsNullOrWhiteSpace(request.Reason))
				{
					return TypedResults.Problem("A Deny decision requires a reason.", statusCode: StatusCodes.Status400BadRequest);
				}

				string? decidedBy = context.RequestServices.GetService<IWorkflowApprovalUserResolver>()?.GetUserId(context.User);

				return await ResolveAsync(context, taskHub, approvals, approvalId, new ApprovalResult(decision, request.Reason), decidedBy, cancellationToken)
					.ConfigureAwait(false);
			})
			.WithName("DecideApproval")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes(
			[
				StatusCodes.Status400BadRequest,
				StatusCodes.Status409Conflict,
				StatusCodes.Status410Gone,
				StatusCodes.Status501NotImplemented,
			])
			.WithSummary("Approves or denies a pending approval, and queues the decision to the workflow.")
			.RequireAuthorization(WorkflowApiPolicies.APPROVALS_DECIDE);

	/// <summary>Offers a result for an approval the caller may see, and says what became of it.</summary>
	/// <returns>
	/// A task completing with <c>202</c> once accepted; <c>404</c> for an approval that is not there for this caller;
	/// <c>409</c> once resolved; or <c>410</c> once expired.
	/// </returns>
	private static async Task<Results<Accepted, NotFound, ProblemHttpResult>> ResolveAsync(
		HttpContext context,
		string taskHub,
		IWorkflowApprovalClient approvals,
		string approvalId,
		ApprovalResult result,
		string? decidedBy,
		CancellationToken cancellationToken)
	{
		// The group never changes, so checking it before the compare-and-set below leaves no gap.
		if (await FindForCallerAsync(context, taskHub, approvals, approvalId, cancellationToken).ConfigureAwait(false) is null)
		{
			return TypedResults.NotFound();
		}

		WorkflowApprovalResolveResult outcome = await approvals.ResolveApprovalAsync(approvalId, result, decidedBy, cancellationToken)
			.ConfigureAwait(false);

		return outcome switch
		{
			// Accepted, not applied: the workflow takes the decision on its next turn.
			WorkflowApprovalResolveResult.Accepted => TypedResults.Accepted(
				new Uri(WorkflowEndpoints.RouteFor(context, taskHub, $"approvals/{approvalId}"), UriKind.Relative)),
			WorkflowApprovalResolveResult.NotFound => TypedResults.NotFound(),
			WorkflowApprovalResolveResult.AlreadyResolved => TypedResults.Problem(
				"The approval no longer waits for a decision: it was decided or closed.",
				statusCode: StatusCodes.Status409Conflict),
			WorkflowApprovalResolveResult.Expired => TypedResults.Problem("The approval has expired.", statusCode: StatusCodes.Status410Gone),
			_ => TypedResults.Problem(
				"The approval does not accept this decision: only the engine records a timeout.",
				statusCode: StatusCodes.Status403Forbidden),
		};
	}

	/// <summary>Reads an approval, if there is one with this id in one of the caller's groups.</summary>
	/// <returns>A task completing with the approval, or <see langword="null"/>, which never says which of the two was missing.</returns>
	private static async Task<WorkflowApproval?> FindForCallerAsync(
		HttpContext context,
		string taskHub,
		IWorkflowApprovalClient approvals,
		string approvalId,
		CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(approvalId))
		{
			return null;
		}

		IReadOnlyList<string> groups = await ReadCallerGroupsAsync(context, taskHub, cancellationToken).ConfigureAwait(false);
		if (groups.Count == 0)
		{
			return null;
		}

		WorkflowApproval? approval = await approvals.GetApprovalAsync(approvalId, cancellationToken).ConfigureAwait(false);
		if (approval is null || !IsAmong(groups, approval))
		{
			return null;
		}

		// The group rule came first and both must allow: an approval outside the caller's groups and one whose execution
		// is hidden, missing or gone answer the same, so neither proves that the approval exists.
		if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
			&& (context.ResolveState(taskHub) is not { } state
				|| !await WorkflowEndpoints.IsExecutionVisibleAsync(state, patterns, approval.Request.InstanceId, approval.Request.ExecutionId, cancellationToken).ConfigureAwait(false)))
		{
			return null;
		}

		return approval;
	}

	/// <summary>Asks the host's authorizer which groups the caller is in.</summary>
	/// <returns>A task completing with the groups; none when no authorizer is registered.</returns>
	private static async Task<IReadOnlyList<string>> ReadCallerGroupsAsync(HttpContext context, string taskHub, CancellationToken cancellationToken)
	{
		// Approvals stay closed until a host says who may decide them.
		if (context.RequestServices.GetService<IWorkflowApprovalAuthorizer>() is not { } authorizer)
		{
			return [];
		}

		IReadOnlyList<string>? groups = await authorizer.GetGroupsAsync(context.User, taskHub, cancellationToken).ConfigureAwait(false);
		return groups is null ? [] : [.. groups.Where(static name => !string.IsNullOrWhiteSpace(name))];
	}

	private static bool IsAmong(IReadOnlyList<string> groups, WorkflowApproval approval)
		=> groups.Contains(approval.Request.GroupName, StringComparer.OrdinalIgnoreCase);

	/// <summary>Resolves the hub's approval client, when the hub exists and its store keeps approvals.</summary>
	private static IWorkflowApprovalClient? ResolveApprovals(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is IWorkflowApprovalStore
			? context.RequestServices.GetKeyedService<IWorkflowApprovalClient>(taskHub)
			: null;

	/// <summary>Tells a hub whose store keeps no approvals from a hub that is not there.</summary>
	private static bool LacksApprovalStore(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not (null or IWorkflowApprovalStore);

	private static ProblemHttpResult ApprovalFacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the approval facet.",
			statusCode: StatusCodes.Status501NotImplemented);
}
