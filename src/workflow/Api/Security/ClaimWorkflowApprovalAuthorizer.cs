// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Takes a caller's approval groups from its claims: each claim of one type names one group.
/// </summary>
/// <param name="claimType">The claim type that names a group.</param>
/// <remarks>
/// A value is one whole group name, never split on spaces as a scope is: a group name may contain them. A caller without
/// the claim, an API key included, belongs to no group.
/// </remarks>
internal sealed class ClaimWorkflowApprovalAuthorizer(string claimType) : IWorkflowApprovalAuthorizer
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> GetGroupsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(caller);

		return Task.FromResult<IReadOnlyList<string>>([.. caller.FindAll(claimType).Select(static claim => claim.Value)]);
	}
}
