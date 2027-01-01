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
		[FromServices] IOpsRotaPlusOverrideStore overrides,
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
		List<OnCallResponse> onCall = [];

		// A window of one microsecond, the resolution of the store, holds what covers the instant.
		DateTime after = instant.AddTicks(TimeSpan.TicksPerMicrosecond);

		foreach (Guid group in groups)
		{
			// Who is on call is what assignment and escalation read; the rows below only say why.
			IReadOnlyList<Guid> users = await overrides.GetOnCallAsync(group, instant, cancellationToken).ConfigureAwait(false);

			if (users.Count == 0)
			{
				continue;
			}

			IReadOnlyList<ShiftRoster> shifts = await data.GetShiftRostersByAssignmentGroupAsync(group, instant, after, cancellationToken).ConfigureAwait(false);
			IReadOnlyList<OnCallOverride> handOvers = await overrides.ListAsync(instant, after, group, cancellationToken: cancellationToken).ConfigureAwait(false);

			IReadOnlySet<Guid> inactive = await RotaSchedule
				.InactiveAsync(data, shifts.Select(static shift => shift.UserId).Concat(handOvers.Select(static item => item.UserId)), cancellationToken)
				.ConfigureAwait(false);
			IReadOnlyList<OnCallReason> reasons = RotaSchedule.At(instant, shifts, handOvers, inactive);

			onCall.AddRange(users.SelectMany(user => reasons
				.Where(reason => reason.UserId == user)
				.Select(static reason => reason.Override is { } handOver ? Responses.OnCall(handOver) : Responses.OnCall(reason.Shift!))));
		}

		return TypedResults.Ok(Paging.Cut(onCall, skip, take, static entry => entry));
	}
}
