// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class ScheduleEndpoints
{
	private const int MAX_DAYS = 366;

	public static void Map(RouteGroupBuilder api)
		=> api.MapGet("/assignment-groups/{id:guid}/schedule", GetAsync).WithName("GetSchedule").WithTags("Schedule")
			.RequireAuthorization(OpsRotaPlusApiPolicyNames.READ).ProducesProblem(StatusCodes.Status404NotFound);

	private static async Task<Results<Ok<ListResponse<ScheduleSegmentResponse>>, ValidationProblem, ProblemHttpResult>> GetAsync(
		Guid id,
		DateTimeOffset? from,
		DateTimeOffset? to,
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusDataOperations data,
		[FromServices] IOpsRotaPlusOverrideStore overrides,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();

		if (from is null || to is null || to <= from || to.Value - from.Value > TimeSpan.FromDays(MAX_DAYS))
		{
			errors.Add("to", "Give from and to, with to after from and at most 366 days later.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		if (Paging.Check(skip, take) is { } badPage)
		{
			return badPage;
		}

		if (await data.GetAssignmentGroupByIdAsync(id, cancellationToken).ConfigureAwait(false) is null)
		{
			return TypedResults.Problem(title: "There is no such assignment group.", statusCode: StatusCodes.Status404NotFound);
		}

		IReadOnlyList<OnCallStretch> stretches = await RotaSchedule
			.LoadAsync(id, from!.Value.UtcDateTime, to!.Value.UtcDateTime, data, overrides, cancellationToken)
			.ConfigureAwait(false);

		return TypedResults.Ok(Paging.Cut(stretches, skip, take, Responses.From));
	}
}
