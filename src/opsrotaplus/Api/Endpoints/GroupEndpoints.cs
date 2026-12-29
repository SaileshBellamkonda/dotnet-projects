// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class GroupEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/groups").WithTags("Groups");
		group.MapGet("/", ListAsync).WithName("ListGroups").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapGet("/{id:guid}", GetAsync).WithName("GetGroup").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPost("/", CreateAsync).WithName("CreateGroup").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPatch("/{id:guid}", UpdateAsync).WithName("UpdateGroup").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteGroup").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapGet("/{id:guid}/users", ListUsersAsync).WithName("ListGroupUsers").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPut("/{id:guid}/users/{userId:guid}", AddUserAsync).WithName("AddGroupUser").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapDelete("/{id:guid}/users/{userId:guid}", RemoveUserAsync).WithName("RemoveGroupUser").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<ListResponse<GroupResponse>>, ValidationProblem>> ListAsync(
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		var items = await data.GetActiveGroupsAsync(cancellationToken).ConfigureAwait(false);

		return Paging.Page(items.OrderBy(static group => group.Name, StringComparer.Ordinal), skip, take, Responses.From);
	}

	private static async Task<Results<Ok<GroupResponse>, NotFound>> GetAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.GetGroupByIdAsync(id, cancellationToken).ConfigureAwait(false) is { } found
			? TypedResults.Ok(Responses.From(found))
			: TypedResults.NotFound();

	private static async Task<Results<Created<CreatedResponse>, ValidationProblem>> CreateAsync(
		[FromBody] CreateGroupRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireText("name", request.Name);
		errors.RequireObjectIfGiven("metadata", request.Metadata);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		Guid id = await data.CreateGroupAsync(new GroupCreateRequest
		{
			Name = request.Name,
			Description = request.Description,
			Metadata = request.Metadata ?? new JsonObject(),
			IsActive = request.IsActive
		}, cancellationToken).ConfigureAwait(false);

		return TypedResults.Created($"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/groups/{id}", new CreatedResponse { Id = id });
	}

	private static async Task<Results<NoContent, NotFound, ValidationProblem>> UpdateAsync(
		Guid id,
		[FromBody] UpdateGroupRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireTextIfGiven("name", request.Name);
		errors.RequireObjectIfGiven("metadata", request.Metadata);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		return await data.UpdateGroupAsync(new GroupUpdateRequest
		{
			Id = id,
			Name = request.Name,
			Description = request.Description,
			ClearDescription = request.ClearDescription,
			Metadata = request.Metadata,
			IsActive = request.IsActive
		}, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
	}

	private static async Task<Results<NoContent, NotFound>> DeleteAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.DeleteGroupAsync(id, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();

	private static async Task<Results<Ok<ListResponse<UserResponse>>, NotFound, ValidationProblem>> ListUsersAsync(
		Guid id,
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		if (Paging.Check(skip, take) is { } problem)
		{
			return problem;
		}

		if (await data.GetGroupByIdAsync(id, cancellationToken).ConfigureAwait(false) is null)
		{
			return TypedResults.NotFound();
		}

		IReadOnlyList<User> users = await data.GetActiveUsersInGroupAsync(id, cancellationToken).ConfigureAwait(false);

		return TypedResults.Ok(Paging.Cut(users.OrderBy(static user => user.UserId, StringComparer.Ordinal), skip, take, Responses.From));
	}

	private static async Task<Results<NoContent, NotFound>> AddUserAsync(
		Guid id,
		Guid userId,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		if (await data.GetGroupByIdAsync(id, cancellationToken).ConfigureAwait(false) is null
			|| await data.GetUserByIdAsync(userId, cancellationToken).ConfigureAwait(false) is null)
		{
			return TypedResults.NotFound();
		}

		// False says that the user was a member already, which is what the caller asked for.
		await data.AddUserToGroupAsync(userId, id, cancellationToken).ConfigureAwait(false);

		return TypedResults.NoContent();
	}

	private static async Task<Results<NoContent, NotFound>> RemoveUserAsync(
		Guid id,
		Guid userId,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
		=> await data.RemoveUserFromGroupAsync(userId, id, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
}
