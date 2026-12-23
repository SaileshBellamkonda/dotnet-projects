// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Takes a caller's workflow names from its claims: each claim of one type is one name pattern.
/// </summary>
/// <param name="claimType">The claim type that holds a pattern.</param>
/// <remarks>
/// A value is one whole pattern, never split on spaces: a workflow name may contain them. A caller without the claim sees
/// no name. An API key caller gets the names of its key instead.
/// </remarks>
internal sealed class ClaimWorkflowNameAuthorizer(string claimType) : IWorkflowNameAuthorizer
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<string>> GetNamePatternsAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(caller);

		if (WorkflowApiKeyClaims.TryRead(caller, out IReadOnlyList<string> keyNames))
		{
			return Task.FromResult(keyNames);
		}

		return Task.FromResult<IReadOnlyList<string>>([.. caller.FindAll(claimType).Select(static claim => claim.Value)]);
	}
}
