// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class AutomationRuleEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/automation-rules").WithTags("AutomationRules");
		group.MapGet("/", ListAsync).WithName("ListAutomationRules").RequireAuthorization(OpsRotaPlusApiPolicyNames.ADMIN);
		group.MapGet("/{id:guid}", GetAsync).WithName("GetAutomationRule").RequireAuthorization(OpsRotaPlusApiPolicyNames.ADMIN);
		group.MapPost("/", CreateAsync).WithName("CreateAutomationRule").RequireAuthorization(OpsRotaPlusApiPolicyNames.ADMIN).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPatch("/{id:guid}", UpdateAsync).WithName("UpdateAutomationRule").RequireAuthorization(OpsRotaPlusApiPolicyNames.ADMIN).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteAutomationRule").RequireAuthorization(OpsRotaPlusApiPolicyNames.ADMIN).ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<ListResponse<AutomationRuleResponse>>, ValidationProblem>> ListAsync(
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		var items = await data.GetActiveAutomationRulesAsync(cancellationToken).ConfigureAwait(false);

		return Paging.Page(items.OrderBy(static rule => rule.Order).ThenBy(static rule => rule.Id), skip, take, Responses.From);
	}

	private static async Task<Results<Ok<AutomationRuleResponse>, NotFound>> GetAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.GetAutomationRuleByIdAsync(id, cancellationToken).ConfigureAwait(false) is { } found
			? TypedResults.Ok(Responses.From(found))
			: TypedResults.NotFound();

	private static async Task<Results<Created<CreatedResponse>, ValidationProblem>> CreateAsync(
		[FromBody] CreateAutomationRuleRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireObjectIfGiven("conditions", request.Conditions);
		errors.RequireObjectIfGiven("toolConfig", request.ToolConfig);
		errors.RequireObjectIfGiven("metadata", request.Metadata);

		// A body can give null for a required member.
		errors.RequireText("tool", request.Tool);
		AutomationTool? tool = errors.Name<AutomationTool>("tool", request.Tool);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		Guid id = await data.CreateAutomationRuleAsync(new AutomationRuleCreateRequest
		{
			Description = request.Description,
			Order = request.Order,
			Conditions = request.Conditions ?? AlwaysMatches(),
			Tool = tool!.Value,
			ToolConfig = request.ToolConfig ?? new JsonObject(),
			IsActive = request.IsActive,
			Metadata = request.Metadata ?? new JsonObject()
		}, cancellationToken).ConfigureAwait(false);

		return TypedResults.Created($"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/automation-rules/{id}", new CreatedResponse { Id = id });
	}

	private static async Task<Results<NoContent, NotFound, ValidationProblem>> UpdateAsync(
		Guid id,
		[FromBody] UpdateAutomationRuleRequest request,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireObjectIfGiven("conditions", request.Conditions);
		errors.RequireObjectIfGiven("toolConfig", request.ToolConfig);
		errors.RequireObjectIfGiven("metadata", request.Metadata);
		AutomationTool? tool = errors.Name<AutomationTool>("tool", request.Tool);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		return await data.UpdateAutomationRuleAsync(new AutomationRuleUpdateRequest
		{
			Id = id,
			Description = request.Description,
			ClearDescription = request.ClearDescription,
			Order = request.Order,
			Conditions = request.Conditions,
			Tool = tool,
			ToolConfig = request.ToolConfig,
			IsActive = request.IsActive,
			Metadata = request.Metadata
		}, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();
	}

	private static async Task<Results<NoContent, NotFound>> DeleteAsync(Guid id, [FromServices] IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
		=> await data.DeleteAutomationRuleAsync(id, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();

	private static JsonObject AlwaysMatches() => new() { ["true"] = new JsonArray() };
}
