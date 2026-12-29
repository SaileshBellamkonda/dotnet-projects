// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// The rules by which the caller of a request finds and decides an approval. Every way of deciding goes through them, so
/// that the ways cannot drift apart.
/// </summary>
/// <remarks>
/// The caller is <see cref="HttpContext.User"/>. These rules come after the authorization policy of the route, which
/// whoever calls them has to have passed: they do not repeat it.
/// </remarks>
internal static class WorkflowApprovalService
{
	/// <summary>Resolves the hub's approval client, when the hub exists and its store keeps approvals.</summary>
	/// <param name="context">The request.</param>
	/// <param name="taskHub">The task hub.</param>
	/// <returns>The client, or <see langword="null"/>.</returns>
	public static IWorkflowApprovalClient? ResolveApprovals(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is IWorkflowApprovalStore
			? context.RequestServices.GetKeyedService<IWorkflowApprovalClient>(taskHub)
			: null;

	/// <summary>Tells a hub whose store keeps no approvals from a hub that is not there.</summary>
	/// <param name="context">The request.</param>
	/// <param name="taskHub">The task hub.</param>
	/// <returns><see langword="true"/> when the hub is there and its store keeps no approvals; otherwise, <see langword="false"/>.</returns>
	public static bool LacksApprovalStore(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not (null or IWorkflowApprovalStore);

	/// <summary>Asks the host's authorizer which groups the caller is in.</summary>
	/// <param name="context">The request.</param>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task completing with the groups; none when no authorizer is registered.</returns>
	public static async Task<IReadOnlyList<string>> ReadCallerGroupsAsync(HttpContext context, string taskHub, CancellationToken cancellationToken = default)
	{
		// Approvals stay closed until a host says who may decide them.
		if (context.RequestServices.GetService<IWorkflowApprovalAuthorizer>() is not { } authorizer)
		{
			return [];
		}

		IReadOnlyList<string>? groups = await authorizer.GetGroupsAsync(context.User, taskHub, cancellationToken).ConfigureAwait(false);
		return groups is null ? [] : [.. groups.Where(static name => !string.IsNullOrWhiteSpace(name))];
	}

	/// <summary>Says whether an approval asks one of some groups, compared without regard to case.</summary>
	/// <param name="groups">The groups.</param>
	/// <param name="approval">The approval.</param>
	/// <returns><see langword="true"/> when the approval's group is among them; otherwise, <see langword="false"/>.</returns>
	public static bool IsAmong(IReadOnlyList<string> groups, WorkflowApproval approval)
		=> groups.Contains(approval.Request.GroupName, StringComparer.OrdinalIgnoreCase);

	/// <summary>Reads an approval, if there is one with this id that the caller may see.</summary>
	/// <param name="context">The request.</param>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="approvals">The approval client of the hub.</param>
	/// <param name="approvalId">The approval id.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task completing with the approval, or <see langword="null"/>, which never says why the caller does not get it.</returns>
	/// <remarks>The caller sees an approval of one of its groups whose execution its workflow name patterns do not hide.</remarks>
	public static async Task<WorkflowApproval?> FindForCallerAsync(
		HttpContext context,
		string taskHub,
		IWorkflowApprovalClient approvals,
		string approvalId,
		CancellationToken cancellationToken = default)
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

	/// <summary>Says whether a decision is refused for having no reason.</summary>
	/// <param name="decision">The decision.</param>
	/// <param name="reason">The reason given.</param>
	/// <returns><see langword="true"/> for a Deny whose reason is missing or blank; otherwise, <see langword="false"/>.</returns>
	public static bool LacksRequiredReason(ApprovalDecision decision, string? reason)
		=> decision == ApprovalDecision.Deny && string.IsNullOrWhiteSpace(reason);

	/// <summary>Gets who is recorded as deciding when the caller decides.</summary>
	/// <param name="context">The request.</param>
	/// <returns>The user id the registered <see cref="IWorkflowApprovalUserResolver"/> gives the caller, or <see langword="null"/>.</returns>
	public static string? GetDecider(HttpContext context)
		=> context.RequestServices.GetService<IWorkflowApprovalUserResolver>()?.GetUserId(context.User);

	/// <summary>Offers a result for an approval the caller may see, and says what became of it.</summary>
	/// <param name="context">The request.</param>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="approvals">The approval client of the hub.</param>
	/// <param name="approvalId">The approval id.</param>
	/// <param name="result">The decision and its reason.</param>
	/// <param name="decidedBy">Who decides, as <see cref="GetDecider"/> gives it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A task completing with what became of the result; <see cref="WorkflowApprovalResolveResult.NotFound"/> also for an
	/// approval that is not there for this caller.
	/// </returns>
	public static async Task<WorkflowApprovalResolveResult> ResolveAsync(
		HttpContext context,
		string taskHub,
		IWorkflowApprovalClient approvals,
		string approvalId,
		ApprovalResult result,
		string? decidedBy,
		CancellationToken cancellationToken = default)
	{
		// The group never changes, so checking it before the compare-and-set below leaves no gap.
		if (await FindForCallerAsync(context, taskHub, approvals, approvalId, cancellationToken).ConfigureAwait(false) is null)
		{
			return WorkflowApprovalResolveResult.NotFound;
		}

		return await approvals.ResolveApprovalAsync(approvalId, result, decidedBy, cancellationToken).ConfigureAwait(false);
	}
}
