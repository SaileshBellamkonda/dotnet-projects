// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class AssignmentGroupEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/assignment-groups").WithTags("AssignmentGroups");
		group.MapGet("/", ListAsync).WithName("ListAssignmentGroups").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapGet("/{id:guid}", GetAsync).WithName("GetAssignmentGroup").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPost("/", CreateAsync).WithName("CreateAssignmentGroup").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPatch("/{id:guid}", UpdateAsync).WithName("UpdateAssignmentGroup").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteAssignmentGroup").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<ListResponse<AssignmentGroupResponse>>, ValidationProblem>> ListAsync(
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		var items = await data.GetActiveAssignmentGroupsAsync(cancellationToken).ConfigureAwait(false);

		return Paging.Page(items.OrderBy(static group => group.GroupName, StringComparer.Ordinal), skip, take, Responses.From);
	}

	private static async Task<Results<Ok<AssignmentGroupResponse>, NotFound>> GetAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.GetAssignmentGroupByIdAsync(id, cancellationToken).ConfigureAwait(false) is { } found
			? TypedResults.Ok(Responses.From(found))
			: TypedResults.NotFound();

	private static async Task<Results<Created<CreatedResponse>, ValidationProblem>> CreateAsync(
		[FromBody] CreateAssignmentGroupRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireText("groupId", request.GroupId);
		errors.RequireText("groupName", request.GroupName);
		errors.RequireObjectIfGiven("metadata", request.Metadata);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		Guid id = await data.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest
		{
			GroupId = request.GroupId,
			GroupName = request.GroupName,
			Description = request.Description,
			Metadata = request.Metadata ?? new JsonObject(),
			IsActive = request.IsActive
		}, cancellationToken).ConfigureAwait(false);

		return TypedResults.Created($"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/assignment-groups/{id}", new CreatedResponse { Id = id });
	}

	private static async Task<Results<NoContent, NotFound, ValidationProblem>> UpdateAsync(
		Guid id,
		[FromBody] UpdateAssignmentGroupRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireTextIfGiven("groupId", request.GroupId);
		errors.RequireTextIfGiven("groupName", request.GroupName);
		errors.RequireObjectIfGiven("metadata", request.Metadata);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		return await data.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest
		{
			Id = id,
			GroupId = request.GroupId,
			GroupName = request.GroupName,
			Description = request.Description,
			ClearDescription = request.ClearDescription,
			Metadata = request.Metadata,
			IsActive = request.IsActive
		}, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
	}

	private static async Task<Results<NoContent, NotFound>> DeleteAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.DeleteAssignmentGroupAsync(id, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
}
