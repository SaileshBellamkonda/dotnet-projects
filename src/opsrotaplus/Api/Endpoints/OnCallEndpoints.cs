// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class OnCallEndpoints
{
	public static void Map(RouteGroupBuilder api)
		=> api.MapGet("/oncall", ListAsync).WithName("ListOnCall").WithTags("OnCall").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);

	private static async Task<Results<Ok<ListResponse<OnCallResponse>>, NotFound, ValidationProblem>> ListAsync(
		DateTimeOffset? at,
		Guid? assignmentGroupId,
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusDataOperations data,
		[FromServices] IServiceProvider services,
		CancellationToken cancellationToken)
	{
		if (Paging.Check(skip, take) is { } problem)
		{
			return problem;
		}

		List<Guid> groups;

		if (assignmentGroupId is { } asked)
		{
			if (await data.GetAssignmentGroupByIdAsync(asked, cancellationToken).ConfigureAwait(false) is null)
			{
				return TypedResults.NotFound();
			}

			groups = [asked];
		}
		else
		{
			IReadOnlyList<AssignmentGroup> active = await data.GetActiveAssignmentGroupsAsync(cancellationToken).ConfigureAwait(false);
			groups = [.. active.OrderBy(static group => group.GroupName, StringComparer.Ordinal).Select(static group => group.Id)];
		}

		TimeProvider clock = services.GetService<TimeProvider>() ?? TimeProvider.System;
		DateTime instant = (at ?? clock.GetUtcNow()).UtcDateTime;
		List<ShiftRoster> shifts = [];

		foreach (Guid group in groups)
		{
			// A window of one microsecond, the resolution of the store, holds the shifts that cover the instant.
			IReadOnlyList<ShiftRoster> covering = await data
				.GetShiftRostersByAssignmentGroupAsync(group, instant, instant.AddTicks(TimeSpan.TicksPerMicrosecond), cancellationToken)
				.ConfigureAwait(false);
			shifts.AddRange(covering.OrderByDescending(static shift => shift.Priority).ThenBy(static shift => shift.StartTime).ThenBy(static shift => shift.Id));
		}

		return TypedResults.Ok(Paging.Cut(shifts, skip, take, Responses.OnCall));
	}
}
