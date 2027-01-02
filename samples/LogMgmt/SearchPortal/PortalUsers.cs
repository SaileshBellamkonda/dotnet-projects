// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.LogMgmt.Api;
using GoldBull.LogMgmt.Security;

namespace GoldBull.LogMgmt.SearchPortal;

/// <summary>The two users of the sample and what each may do.</summary>
internal static class PortalUsers
{
	/// <summary>Alice reads every application, exception details and the audit, and sees the holds.</summary>
	public const string ALICE = "alice";

	/// <summary>Bob reads the shop application only, without exception details.</summary>
	public const string BOB = "bob";

	public static readonly Guid Shop = Guid.Parse("11111111-2222-3333-4444-555555555555");

	public static readonly Guid Billing = Guid.Parse("22222222-2222-3333-4444-555555555555");

	public static bool Exists(string name) => name is ALICE or BOB;

	public static ClaimsPrincipal Principal(string name, string scheme)
	{
		string scopes = name == ALICE
			? $"{LogMgmtApiPolicyNames.READ} {LogMgmtApiPolicyNames.READ_SENSITIVE} {LogMgmtApiPolicyNames.HOLDS}"
			: LogMgmtApiPolicyNames.READ;

		return new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", name), new Claim("name", name), new Claim("scope", scopes)], scheme, "name", "role"));
	}
}

/// <summary>Says which applications a caller may read. A real host asks its own records.</summary>
internal sealed class PortalAuthorizer : ILogQueryAuthorizer
{
	public Task<LogQueryAccess> GetAccessAsync(ClaimsPrincipal caller, CancellationToken cancellationToken = default)
		=> Task.FromResult(caller.FindFirst("sub")?.Value switch
		{
			PortalUsers.ALICE => LogQueryAccess.All,
			PortalUsers.BOB => LogQueryAccess.To([PortalUsers.Shop]),
			_ => LogQueryAccess.None,
		});
}
