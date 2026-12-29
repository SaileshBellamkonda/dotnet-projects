// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class UserEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/users").WithTags("Users");
		group.MapGet("/", ListAsync).WithName("ListUsers").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapGet("/{id:guid}", GetAsync).WithName("GetUser").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPost("/", CreateAsync).WithName("CreateUser").RequireAuthorization(OpsRotaPlusApiPolicyNames.ADMIN).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPatch("/{id:guid}", UpdateAsync).WithName("UpdateUser").RequireAuthorization(OpsRotaPlusApiPolicyNames.ADMIN).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteUser").RequireAuthorization(OpsRotaPlusApiPolicyNames.ADMIN).ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<ListResponse<UserResponse>>, ValidationProblem>> ListAsync(
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		var items = await data.GetActiveUsersAsync(cancellationToken).ConfigureAwait(false);

		return Paging.Page(items.OrderBy(static user => user.UserId, StringComparer.Ordinal), skip, take, Responses.From);
	}

	private static async Task<Results<Ok<UserResponse>, NotFound>> GetAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(false) is { } found
			? TypedResults.Ok(Responses.From(found))
			: TypedResults.NotFound();

	private static async Task<Results<Created<CreatedResponse>, ValidationProblem>> CreateAsync(
		[FromBody] CreateUserRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireText("userId", request.UserId);
		errors.RequireText("email", request.Email);
		errors.RequireEmailIfGiven("email", request.Email);
		errors.RequireObjectIfGiven("metadata", request.Metadata);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		Guid id = await data.CreateUserAsync(new UserCreateRequest
		{
			UserId = request.UserId,
			FullName = request.FullName,
			Email = request.Email,
			Phone = request.Phone,
			Metadata = request.Metadata ?? new JsonObject(),
			IsActive = request.IsActive
		}, cancellationToken).ConfigureAwait(false);

		return TypedResults.Created($"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/users/{id}", new CreatedResponse { Id = id });
	}

	private static async Task<Results<NoContent, NotFound, ValidationProblem>> UpdateAsync(
		Guid id,
		[FromBody] UpdateUserRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireTextIfGiven("userId", request.UserId);
		errors.RequireEmailIfGiven("email", request.Email);
		errors.RequireObjectIfGiven("metadata", request.Metadata);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		return await data.UpdateUserAsync(new UserUpdateRequest
		{
			Id = id,
			UserId = request.UserId,
			FullName = request.FullName,
			ClearFullName = request.ClearFullName,
			Email = request.Email,
			Phone = request.Phone,
			ClearPhone = request.ClearPhone,
			Metadata = request.Metadata,
			IsActive = request.IsActive
		}, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
	}

	private static async Task<Results<NoContent, NotFound>> DeleteAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.DeleteUserAsync(id, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
}
