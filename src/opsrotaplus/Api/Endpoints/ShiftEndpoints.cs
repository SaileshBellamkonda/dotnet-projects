// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class ShiftEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/shifts").WithTags("Shifts");
		group.MapGet("/", ListAsync).WithName("ListShifts").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapGet("/{id:guid}", GetAsync).WithName("GetShift").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPost("/", CreateAsync).WithName("CreateShift").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPatch("/{id:guid}", UpdateAsync).WithName("UpdateShift").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteShift").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<ListResponse<ShiftResponse>>, ValidationProblem>> ListAsync(
		Guid? assignmentGroupId,
		Guid? userId,
		DateTimeOffset? from,
		DateTimeOffset? to,
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();

		if (assignmentGroupId is null == userId is null)
		{
			errors.Add("assignmentGroupId", "Give either assignmentGroupId or userId.");
		}

		errors.RequireIdentifier("assignmentGroupId", assignmentGroupId);
		errors.RequireIdentifier("userId", userId);

		if (from is null || to is null || to <= from)
		{
			errors.Add("to", "Give from and to, with to after from.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		IReadOnlyList<ShiftRoster> shifts = assignmentGroupId is { } group
			? await data.GetShiftRostersByAssignmentGroupAsync(group, from!.Value.UtcDateTime, to!.Value.UtcDateTime, cancellationToken).ConfigureAwait(false)
			: await data.GetShiftRostersByUserAsync(userId!.Value, from!.Value.UtcDateTime, to!.Value.UtcDateTime, cancellationToken).ConfigureAwait(false);

		return Paging.Page(shifts.OrderBy(static shift => shift.StartTime).ThenByDescending(static shift => shift.Priority).ThenBy(static shift => shift.Id), skip, take, Responses.From);
	}

	private static async Task<Results<Ok<ShiftResponse>, NotFound>> GetAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.GetShiftRosterByIdAsync(id, cancellationToken).ConfigureAwait(false) is { } found
			? TypedResults.Ok(Responses.From(found))
			: TypedResults.NotFound();

	private static async Task<Results<Created<CreatedResponse>, ValidationProblem>> CreateAsync(
		[FromBody] CreateShiftRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireIdentifier("assignmentGroupId", request.AssignmentGroupId);
		errors.RequireIdentifier("userId", request.UserId);
		errors.RequireObjectIfGiven("metadata", request.Metadata);

		if (request.EndTime <= request.StartTime)
		{
			errors.Add("endTime", "The end must be after the start.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		Guid id = await data.CreateShiftRosterAsync(new ShiftRosterCreateRequest
		{
			AssignmentGroupId = request.AssignmentGroupId,
			UserId = request.UserId,
			Priority = request.Priority,
			StartTime = request.StartTime.UtcDateTime,
			EndTime = request.EndTime.UtcDateTime,
			IsVirtual = request.IsVirtual,
			Metadata = request.Metadata ?? new JsonObject()
		}, cancellationToken).ConfigureAwait(false);

		return TypedResults.Created($"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/shifts/{id}", new CreatedResponse { Id = id });
	}

	private static async Task<Results<NoContent, NotFound, ValidationProblem>> UpdateAsync(
		Guid id,
		[FromBody] UpdateShiftRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireIdentifier("assignmentGroupId", request.AssignmentGroupId);
		errors.RequireIdentifier("userId", request.UserId);
		errors.RequireObjectIfGiven("metadata", request.Metadata);

		if (request.EndTime <= request.StartTime)
		{
			errors.Add("endTime", "The end must be after the start.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		return await data.UpdateShiftRosterAsync(new ShiftRosterUpdateRequest
		{
			Id = id,
			AssignmentGroupId = request.AssignmentGroupId,
			UserId = request.UserId,
			Priority = request.Priority,
			StartTime = request.StartTime?.UtcDateTime,
			EndTime = request.EndTime?.UtcDateTime,
			IsVirtual = request.IsVirtual,
			Metadata = request.Metadata
		}, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
	}

	private static async Task<Results<NoContent, NotFound>> DeleteAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.DeleteShiftRosterAsync(id, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
}
