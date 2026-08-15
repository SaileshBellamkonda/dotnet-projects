// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Requires the caller's token, when it carries a hub claim, to name the route's task hub.
/// </summary>
/// <remarks>
/// Mirrors <see cref="ScopeRequirement"/>'s shape, with one difference the claim alone can't resolve: which hub to
/// check against depends on the route being authorized, not just the caller's identity — so
/// <see cref="IsSatisfiedBy"/> takes the target hub as well as the principal, and the requirement itself carries no
/// per-policy value (unlike <see cref="ScopeRequirement"/>, the same check applies to every policy that names a hub in
/// its route; the hub list names none and filters its answer with <see cref="IsSatisfiedBy"/> instead).
/// </remarks>
internal sealed class HubRequirement : IAuthorizationRequirement
{
	/// <summary>The claim type a hub restriction arrives under — space-delimited, like <c>scope</c>.</summary>
	public const string CLAIM_TYPE = "workflow_hub";

	/// <summary>Reports whether a principal is authorized for the given task hub.</summary>
	/// <param name="principal">The caller's identity.</param>
	/// <param name="taskHub">The task hub the route targets.</param>
	/// <returns>
	/// <see langword="true"/> when the principal carries no <see cref="CLAIM_TYPE"/> claim at all — unrestricted,
	/// matching <c>WorkflowApiKeyOptions.HubNames</c>' own empty-default semantics and every JWT issued before this
	/// claim existed — or when one of its space-delimited claim values names <paramref name="taskHub"/>.
	/// </returns>
	public static bool IsSatisfiedBy(ClaimsPrincipal principal, string taskHub)
	{
		ArgumentNullException.ThrowIfNull(principal);

		List<Claim> hubClaims = [.. principal.FindAll(CLAIM_TYPE)];
		if (hubClaims.Count == 0)
		{
			return true;
		}

		foreach (Claim claim in hubClaims)
		{
			if (claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.Contains(taskHub, StringComparer.Ordinal))
			{
				return true;
			}
		}

		return false;
	}
}
