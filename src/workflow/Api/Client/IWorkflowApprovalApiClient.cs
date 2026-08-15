// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Defines the HTTP client interface for the workflow REST API's approval routes: reading and deciding the approvals
/// workflows wait for.
/// </summary>
/// <remarks>
/// <strong>Separate from <see cref="IWorkflowApiClient"/> because the routes are opt-in.</strong> A host maps them only by
/// choosing to (<c>MapWorkflowApprovalApi</c>); read <see cref="WorkflowApiFeatureNames.APPROVALS"/> in
/// <see cref="EntrypointResponse.Features"/> before offering them. Where they are not mapped, every operation answers
/// <c>404</c>, as an unknown hub does.
/// <para>
/// <strong>Only the caller's approval groups are visible.</strong> The server decides which those are; an approval outside
/// them is left out of a list and answered <c>404</c>, exactly as one that does not exist.
/// </para>
/// <para>
/// Every method returns <see cref="ApiResponse{T}"/> for the same reason <see cref="IWorkflowApiClient"/> does, and
/// answers <c>501</c> where the hub's store keeps no approvals.
/// </para>
/// </remarks>
[Headers("Accept: application/json")]
public interface IWorkflowApprovalApiClient
{
	/// <summary>Lists approvals of the caller's groups, oldest request first.</summary>
	/// <param name="taskHub">The task hub to query.</param>
	/// <param name="status">Restricts results to approvals in one of these statuses, by published name; omit for every status.</param>
	/// <param name="groupName">Restricts results to these groups, among the caller's own; omit for all of the caller's.</param>
	/// <param name="instanceId">Restricts results to the approvals of one instance.</param>
	/// <param name="pageSize">Rows per page. The server clamps this.</param>
	/// <param name="continuationToken">The token from a prior page, or <see langword="null"/> for the first.</param>
	/// <param name="cancellationToken">A token to observe while querying.</param>
	/// <returns>
	/// A task completing with one page, empty for a caller in no group; <c>400</c> for an unknown status or a token the server did not
	/// issue; or <c>403</c> without the <see cref="WorkflowApiPolicyNames.APPROVALS_READ"/> scope.
	/// </returns>
	[Get("/v1/api/{taskHub}/approvals")]
	Task<ApiResponse<WorkflowApprovalPageResponse>> ListApprovalsAsync(
		string taskHub,
		[Query(CollectionFormat.Multi)] string[]? status = null,
		[Query(CollectionFormat.Multi)] string[]? groupName = null,
		[Query] string? instanceId = null,
		[Query] int? pageSize = null,
		[Query] string? continuationToken = null,
		CancellationToken cancellationToken = default);

	/// <summary>Reads one approval.</summary>
	/// <param name="taskHub">The task hub holding the approval.</param>
	/// <param name="approvalId">The approval to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the approval, or <c>404</c> when there is none the caller may see.</returns>
	[Get("/v1/api/{taskHub}/approvals/{approvalId}")]
	Task<ApiResponse<WorkflowApprovalResponse>> GetApprovalAsync(string taskHub, string approvalId, CancellationToken cancellationToken = default);

	/// <summary>Approves or denies a pending approval.</summary>
	/// <param name="taskHub">The task hub holding the approval.</param>
	/// <param name="approvalId">The approval to decide.</param>
	/// <param name="request">The decision, and the reason a denial requires.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>
	/// A task completing with <c>202</c> once the decision is recorded and queued to the workflow; <c>400</c> for any
	/// decision but <c>Approve</c> and <c>Deny</c>, or a denial without a reason; <c>401</c> for an API key; <c>403</c> for a
	/// caller that is not a signed-in user or lacks the <see cref="WorkflowApiPolicyNames.APPROVALS_DECIDE"/> scope;
	/// <c>404</c> when there is no approval the caller may see; <c>409</c> once it has been decided or closed; or <c>410</c>
	/// once it has expired.
	/// </returns>
	/// <remarks>Of any number of decisions sent for one approval, at most one is accepted.</remarks>
	[Post("/v1/api/{taskHub}/approvals/{approvalId}/decision")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> DecideApprovalAsync(
		string taskHub,
		string approvalId,
		[Body] DecideApprovalRequest request,
		CancellationToken cancellationToken = default);
}
