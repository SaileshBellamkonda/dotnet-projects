// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Security;

internal static class CallerIdentity
{
	// The claim that names the caller, or null when it cannot serve as an audit actor.
	public static string? Name(HttpContext context)
	{
		string claimType = context.RequestServices.GetRequiredService<OpsRotaPlusApiOptions>().UserClaimType;
		string? name = context.User.FindFirst(claimType)?.Value;

		return string.IsNullOrWhiteSpace(name) || name.Length > OpsRotaPlusAuditActor.MaxLength ? null : name;
	}
}
