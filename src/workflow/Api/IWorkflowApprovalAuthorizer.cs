// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Says which approval groups a caller of the approval routes belongs to.
/// </summary>
/// <remarks>
/// The routes <see cref="WorkflowApiEndpointRouteBuilderExtensions.MapWorkflowApprovalApi"/> maps list, read and decide
/// only the approvals of the groups this returns; every other approval answers as though it did not exist.
/// <para>
/// <strong>Nothing is allowed until a host registers one.</strong> With none registered every caller belongs to no group.
/// Register it in dependency injection with any lifetime: it is resolved from the request, and asked only after the
/// route's authorization policy has passed. For groups carried as claims, see
/// <see cref="WorkflowApiServiceCollectionExtensions.AddWorkflowApprovalClaimAuthorizer"/>.
/// </para>
/// </remarks>
public interface IWorkflowApprovalAuthorizer
{
	/// <summary>Gets the approval groups a caller may read and decide in one task hub.</summary>
	/// <param name="caller">The caller of the request, as it was authenticated.</param>
	/// <param name="taskHub">The task hub the request addresses, as its route names it.</param>
	/// <param name="cancellationToken">A token to observe while looking the groups up.</param>
	/// <returns>A task completing with the group names, compared without regard to case; empty for a caller who may decide for none.</returns>
	/// <remarks>Cancellation abandons the request. An exception fails the request, so nothing is shown or decided.</remarks>
	Task<IReadOnlyList<string>> GetGroupsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default);
}
