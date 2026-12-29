// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class EscalationLevelEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/escalation-levels").WithTags("EscalationLevels");
		group.MapGet("/", ListAsync).WithName("ListEscalationLevels").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapGet("/{id:guid}", GetAsync).WithName("GetEscalationLevel").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPost("/", CreateAsync).WithName("CreateEscalationLevel").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPatch("/{id:guid}", UpdateAsync).WithName("UpdateEscalationLevel").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteEscalationLevel").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<ListResponse<EscalationLevelResponse>>, ValidationProblem>> ListAsync(
		Guid? assignmentGroupId,
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			RequestErrors errors = new();
			errors.RequireIdentifier("assignmentGroupId", assignmentGroupId);
			return errors.ToProblem();
		}

		IReadOnlyList<EscalationMatrix> levels = assignmentGroupId is { } group
			? await data.GetEscalationMatricesByAssignmentGroupIdAsync(group, cancellationToken).ConfigureAwait(false)
			: await data.GetActiveEscalationMatricesAsync(cancellationToken).ConfigureAwait(false);

		return Paging.Page(levels.OrderBy(static level => level.AssignmentGroupId).ThenBy(static level => level.Level).ThenBy(static level => level.Id), skip, take, Responses.From);
	}

	private static async Task<Results<Ok<EscalationLevelResponse>, NotFound>> GetAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.GetEscalationMatrixByIdAsync(id, cancellationToken).ConfigureAwait(false) is { } found
			? TypedResults.Ok(Responses.From(found))
			: TypedResults.NotFound();

	private static async Task<Results<Created<CreatedResponse>, ValidationProblem>> CreateAsync(
		[FromBody] CreateEscalationLevelRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireIdentifier("assignmentGroupId", request.AssignmentGroupId);
		errors.RequireAtLeast("level", request.Level, 1);
		errors.RequireAtLeast("delaySeconds", request.DelaySeconds, 1);
		errors.RequireIdentifier("targetUserId", request.TargetUserId);
		errors.RequireIdentifier("targetGroupId", request.TargetGroupId);
		errors.RequireObjectIfGiven("conditions", request.Conditions);
		EscalationAction? action = errors.Name<EscalationAction>("action", request.Action);
		NotificationType? channel = errors.Name<NotificationType>("notificationType", request.NotificationType);

		if ((request.TargetUserId is null ? 0 : 1) + (request.TargetGroupId is null ? 0 : 1) + (request.TargetOnCall ? 1 : 0) != 1)
		{
			errors.Add("targetOnCall", "Give exactly one of targetUserId, targetGroupId and targetOnCall.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		Guid id = await data.CreateEscalationMatrixAsync(new EscalationMatrixCreateRequest
		{
			AssignmentGroupId = request.AssignmentGroupId,
			Level = request.Level,
			DelaySeconds = request.DelaySeconds,
			Action = action ?? EscalationAction.Notify,
			TargetUserId = request.TargetUserId,
			TargetGroupId = request.TargetGroupId,
			TargetOnCall = request.TargetOnCall,
			NotificationType = channel,
			Conditions = request.Conditions ?? AlwaysApplies(),
			IsActive = request.IsActive
		}, cancellationToken).ConfigureAwait(false);

		return TypedResults.Created($"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/escalation-levels/{id}", new CreatedResponse { Id = id });
	}

	private static async Task<Results<NoContent, NotFound, ValidationProblem>> UpdateAsync(
		Guid id,
		[FromBody] UpdateEscalationLevelRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireIdentifier("assignmentGroupId", request.AssignmentGroupId);
		errors.RequireAtLeast("level", request.Level, 1);
		errors.RequireAtLeast("delaySeconds", request.DelaySeconds, 1);
		errors.RequireIdentifier("targetUserId", request.TargetUserId);
		errors.RequireIdentifier("targetGroupId", request.TargetGroupId);
		errors.RequireObjectIfGiven("conditions", request.Conditions);
		EscalationAction? action = errors.Name<EscalationAction>("action", request.Action);
		NotificationType? channel = errors.Name<NotificationType>("notificationType", request.NotificationType);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		return await data.UpdateEscalationMatrixAsync(new EscalationMatrixUpdateRequest
		{
			Id = id,
			AssignmentGroupId = request.AssignmentGroupId,
			Level = request.Level,
			DelaySeconds = request.DelaySeconds,
			Action = action,
			TargetUserId = request.TargetUserId,
			ClearTargetUserId = request.ClearTargetUserId,
			TargetGroupId = request.TargetGroupId,
			ClearTargetGroupId = request.ClearTargetGroupId,
			TargetOnCall = request.TargetOnCall,
			NotificationType = channel,
			ClearNotificationType = request.ClearNotificationType,
			Conditions = request.Conditions,
			IsActive = request.IsActive
		}, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
	}

	private static async Task<Results<NoContent, NotFound>> DeleteAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.DeleteEscalationMatrixAsync(id, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();

	private static JsonObject AlwaysApplies() => new() { ["true"] = new JsonArray() };
}
