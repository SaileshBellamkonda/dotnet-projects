// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Requires the caller's token to carry a given scope.
/// </summary>
/// <param name="scope">The scope the caller must hold.</param>
/// <remarks>
/// Hand-rolled rather than expressed as <c>RequireClaim</c>, for one reason that matters: a scope claim holds a
/// <em>space-delimited list</em>, so a claim-value comparison matches only a caller who happens to hold exactly
/// one scope. That failure mode is invisible in a single-scope test and appears the moment a real token carries
/// two.
/// </remarks>
internal sealed class ScopeRequirement(string scope) : IAuthorizationRequirement
{
	/// <summary>The claim types a scope may arrive under.</summary>
	/// <remarks>
	/// Both spellings are standard: <c>scope</c> is the OIDC claim name, <c>scp</c> is the abbreviated form some
	/// issuers emit. Accepting both is issuer-tolerant rather than issuer-specific, which is what keeps the
	/// deferred identity-provider decision genuinely open.
	/// </remarks>
	private static readonly string[] _scopeClaimTypes = ["scope", "scp"];

	/// <summary>Gets the scope the caller must hold.</summary>
	public string Scope { get; } = scope;

	/// <summary>Reports whether a principal holds this requirement's scope.</summary>
	/// <param name="principal">The caller's identity.</param>
	/// <returns><see langword="true"/> when any scope claim contains the required scope.</returns>
	public bool IsSatisfiedBy(ClaimsPrincipal principal)
	{
		ArgumentNullException.ThrowIfNull(principal);

		foreach (string claimType in _scopeClaimTypes)
		{
			foreach (Claim claim in principal.FindAll(claimType))
			{
				if (claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
					.Contains(Scope, StringComparer.Ordinal))
				{
					return true;
				}
			}
		}

		return false;
	}
}
