// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class SlaTargetEndpoints
{
	private const int MAX_WARN_PERCENT = 99;

	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/sla-targets").WithTags("SlaTargets");
		group.MapGet("/", ListAsync).WithName("ListSlaTargets").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapGet("/{id:guid}", GetAsync).WithName("GetSlaTarget").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPost("/", CreateAsync).WithName("CreateSlaTarget").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPatch("/{id:guid}", UpdateAsync).WithName("UpdateSlaTarget").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteSlaTarget").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<ListResponse<SlaTargetResponse>>, ValidationProblem>> ListAsync(
		Guid? assignmentGroupId,
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusSlaStore store,
		CancellationToken cancellationToken)
	{
		if (assignmentGroupId == Guid.Empty)
		{
			RequestErrors errors = new();
			errors.RequireIdentifier("assignmentGroupId", assignmentGroupId);
			return errors.ToProblem();
		}

		IReadOnlyList<SlaTarget> targets = await store.ListAsync(assignmentGroupId, cancellationToken).ConfigureAwait(false);

		return Paging.Page(
			targets.OrderBy(static target => target.AssignmentGroupId).ThenBy(static target => target.Severity).ThenBy(static target => target.Id),
			skip,
			take,
			Responses.From);
	}

	private static async Task<Results<Ok<SlaTargetResponse>, NotFound>> GetAsync(Guid id, [FromServices] IOpsRotaPlusSlaStore store, CancellationToken cancellationToken)
		=> await store.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } target
			? TypedResults.Ok(Responses.From(target))
			: TypedResults.NotFound();

	private static async Task<Results<Created<CreatedResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
		[FromBody] CreateSlaTargetRequest request,
		[FromServices] IOpsRotaPlusSlaStore store,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireIdentifier("assignmentGroupId", request.AssignmentGroupId);

		// A body can give null for a required member.
		errors.RequireText("severity", request.Severity);
		AlertSeverity? severity = errors.Name<AlertSeverity>("severity", request.Severity);
		CheckTimes(errors, request.ResolveMinutes, request.WarnPercent);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		// The store has the last word, for two callers that pass this check together.
		if (request.IsActive
			&& await store.FindActiveAsync(request.AssignmentGroupId, severity!.Value, cancellationToken).ConfigureAwait(false) is not null)
		{
			return SecondActiveTarget();
		}

		try
		{
			Guid id = await store.CreateAsync(
				new SlaTargetCreateRequest
				{
					AssignmentGroupId = request.AssignmentGroupId,
					Severity = severity!.Value,
					ResolveMinutes = request.ResolveMinutes,
					WarnPercent = request.WarnPercent,
					IsActive = request.IsActive
				},
				cancellationToken).ConfigureAwait(false);

			return TypedResults.Created($"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/sla-targets/{id}", new CreatedResponse { Id = id });
		}
		catch (InvalidOperationException)
		{
			return SecondActiveTarget();
		}
	}

	private static async Task<Results<NoContent, NotFound, ValidationProblem, ProblemHttpResult>> UpdateAsync(
		Guid id,
		[FromBody] UpdateSlaTargetRequest request,
		[FromServices] IOpsRotaPlusSlaStore store,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		CheckTimes(errors, request.ResolveMinutes, request.WarnPercent);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		try
		{
			bool changed = await store.UpdateAsync(
				new SlaTargetUpdateRequest
				{
					Id = id,
					ResolveMinutes = request.ResolveMinutes,
					WarnPercent = request.WarnPercent,
					ClearWarnPercent = request.ClearWarnPercent,
					IsActive = request.IsActive
				},
				cancellationToken).ConfigureAwait(false);

			return changed ? TypedResults.NoContent() : TypedResults.NotFound();
		}
		catch (InvalidOperationException)
		{
			return SecondActiveTarget();
		}
	}

	private static async Task<Results<NoContent, NotFound>> DeleteAsync(Guid id, [FromServices] IOpsRotaPlusSlaStore store, CancellationToken cancellationToken)
		=> await store.DeleteAsync(id, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.NotFound();

	private static void CheckTimes(RequestErrors errors, int? resolveMinutes, int? warnPercent)
	{
		errors.RequireAtLeast("resolveMinutes", resolveMinutes, 1);
		errors.RequireAtLeast("warnPercent", warnPercent, 1);

		if (warnPercent > MAX_WARN_PERCENT)
		{
			errors.Add("warnPercent", $"The value must be at most {MAX_WARN_PERCENT.ToString(CultureInfo.InvariantCulture)}.");
		}
	}

	private static ProblemHttpResult SecondActiveTarget()
		=> TypedResults.Problem(title: "The group already has an active SLA target for the severity.", statusCode: StatusCodes.Status409Conflict);
}
