// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.OpsRotaPlus.Api.Security;

internal sealed class ScopeRequirement(string scope) : IAuthorizationRequirement
{
	private static readonly string[] _scopeClaimTypes = ["scope", "scp"];

	public bool IsSatisfiedBy(ClaimsPrincipal principal)
		=> _scopeClaimTypes.Any(claimType => principal.FindAll(claimType).Any(claim => claim.Value
			.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Contains(scope, StringComparer.Ordinal)));
}
