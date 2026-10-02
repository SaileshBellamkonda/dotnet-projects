// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Web.WorkflowApi;

/// <summary>
/// For the approval demo only: every caller is in one approval group, whoever the caller is.
/// </summary>
/// <remarks>
/// <strong>Do not use it in a real host</strong>, where it would hand the approvals of the group to everybody who gets
/// in. Take the groups from what is known about the caller, for instance from claims with
/// <c>AddWorkflowApprovalClaimAuthorizer</c>.
/// </remarks>
/// <param name="groupName">The group every caller is in.</param>
internal sealed class DemoApprovalAuthorizer(string groupName) : IWorkflowApprovalAuthorizer
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> GetGroupsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default)
		=> Task.FromResult<IReadOnlyList<string>>([groupName]);
}
