// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.OpsRotaPlus.Api.Security;

// The signed in caller as a user of the rota, and what a policy of the host grants them.
internal static class CallerUser
{
	// The active user the claim names, or null when there is none.
	public static async Task<User?> FindAsync(HttpContext context, IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> CallerIdentity.Name(context) is { } name
			&& await data.GetUserByExternalIdAsync(name, cancellationToken).ConfigureAwait(false) is { IsActive: true } user
				? user
				: null;

	public static async Task<bool> IsGrantedAsync(HttpContext context, string policy)
		=> (await context.RequestServices.GetRequiredService<IAuthorizationService>().AuthorizeAsync(context.User, policy).ConfigureAwait(false)).Succeeded;
}
