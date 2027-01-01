// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class MeEndpoints
{
	public static void Map(RouteGroupBuilder api)
		=> api.MapGet("/me", GetAsync).WithName("GetMe").WithTags("Me").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);

	private static async Task<Ok<MeResponse>> GetAsync(HttpContext context, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
	{
		List<string> policies = [];

		foreach (string policy in OpsRotaPlusApiPolicyNames.All)
		{
			if (await CallerUser.IsGrantedAsync(context, policy).ConfigureAwait(false))
			{
				policies.Add(policy);
			}
		}

		User? user = await CallerUser.FindAsync(context, data, cancellationToken).ConfigureAwait(false);

		return TypedResults.Ok(new MeResponse { UserId = user?.Id, Policies = policies });
	}
}
