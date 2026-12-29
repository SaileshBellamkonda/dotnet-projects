// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

internal static class AlertEndpoints
{
	private const int MAX_DEDUP_KEY_LENGTH = 512;
	private const string RESERVED_DEDUP_KEY_PREFIX = "intake:";

	private const int MAX_TICKET_REFERENCE_LENGTH = 255;

	// The longest identifier a user can have, so a longer claim value is no user of the rota.
	private const int MAX_USER_ID_LENGTH = 63;

	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/alerts").WithTags("Alerts");
		group.MapGet("/", ListAsync).WithName("ListAlerts").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapGet("/{id:guid}", GetAsync).WithName("GetAlert").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPost("/", OpenAsync).WithName("OpenAlert").RequireAuthorization(OpsRotaPlusApiPolicyNames.RESPOND).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPost("/{id:guid}/acknowledge", AcknowledgeAsync).WithName("AcknowledgeAlert").RequireAuthorization(OpsRotaPlusApiPolicyNames.RESPOND).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPost("/{id:guid}/resolve", ResolveAsync).WithName("ResolveAlert").RequireAuthorization(OpsRotaPlusApiPolicyNames.RESPOND).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPost("/{id:guid}/reassign", ReassignAsync).WithName("ReassignAlert").RequireAuthorization(OpsRotaPlusApiPolicyNames.RESPOND).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPost("/{id:guid}/refresh-deadline", RefreshDeadlineAsync).WithName("RefreshAlertDeadline").RequireAuthorization(OpsRotaPlusApiPolicyNames.RESPOND).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapPost("/{id:guid}/ticket", LinkTicketAsync).WithName("LinkAlertTicket").RequireAuthorization(OpsRotaPlusApiPolicyNames.MANAGE).ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<AlertPageResponse>, ValidationProblem>> ListAsync(
		[FromQuery] string[]? status,
		[FromQuery] string[]? severity,
		Guid? assignmentGroupId,
		Guid? assigneeUserId,
		DateTimeOffset? openedFrom,
		DateTimeOffset? openedBefore,
		int? pageSize,
		string? continuationToken,
		[FromServices] IOpsRotaPlusAlertQueries queries,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		List<AlertStatus>? statuses = Names<AlertStatus>(errors, "status", status);
		List<AlertSeverity>? severities = Names<AlertSeverity>(errors, "severity", severity);
		errors.RequireAtLeast("pageSize", pageSize, 1);

		if (pageSize > AlertQuery.MaxPageSize)
		{
			errors.Add("pageSize", $"The value must be at most {AlertQuery.MaxPageSize.ToString(CultureInfo.InvariantCulture)}.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		AlertQuery query = new()
		{
			Statuses = statuses,
			Severities = severities,
			AssignmentGroupId = assignmentGroupId,
			AssigneeUserId = assigneeUserId,
			OpenedFrom = openedFrom?.UtcDateTime,
			OpenedBefore = openedBefore?.UtcDateTime,
			PageSize = pageSize ?? Paging.DEFAULT_TAKE,
			ContinuationToken = continuationToken
		};
		AlertPage page = await queries.ListAsync(query, cancellationToken).ConfigureAwait(false);

		return TypedResults.Ok(new AlertPageResponse
		{
			Alerts = [.. page.Alerts.Select(Responses.From)],
			ContinuationToken = page.ContinuationToken
		});
	}

	private static async Task<Results<Ok<AlertDetailsResponse>, NotFound>> GetAsync(Guid id, [FromServices] IOpsRotaPlusAlertQueries queries, CancellationToken cancellationToken)
		=> await queries.GetDetailsAsync(id, cancellationToken).ConfigureAwait(false) is { } details
			? TypedResults.Ok(Responses.From(details))
			: TypedResults.NotFound();

	private static async Task<Results<Ok<OpenAlertResponse>, Created<OpenAlertResponse>, ValidationProblem>> OpenAsync(
		[FromBody] OpenAlertRequest request,
		[FromServices] IOpsRotaPlusAlertService service,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireIdentifier("assignmentGroupId", request.AssignmentGroupId);
		errors.RequireText("dedupKey", request.DedupKey);
		errors.RequireObjectIfGiven("data", request.Data);
		AlertSeverity? severity = errors.Name<AlertSeverity>("severity", request.Severity);

		// A body can give null for a required member.
		string dedupKey = request.DedupKey ?? string.Empty;

		if (dedupKey.Length > MAX_DEDUP_KEY_LENGTH)
		{
			errors.Add("dedupKey", $"The value is longer than {MAX_DEDUP_KEY_LENGTH.ToString(CultureInfo.InvariantCulture)} characters.");
		}

		// The service reports its own failures under these keys, and an alert opened first would take such a report in.
		if (dedupKey.StartsWith(RESERVED_DEDUP_KEY_PREFIX, StringComparison.OrdinalIgnoreCase))
		{
			errors.Add("dedupKey", $"Keys that start with '{RESERVED_DEDUP_KEY_PREFIX}' are reserved for the service.");
		}

		if (!errors.Any)
		{
			await RequirePageableGroupAsync(errors, request.AssignmentGroupId, data, cancellationToken).ConfigureAwait(false);
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		AlertOpenResult result = await service.OpenAsync(
			new AlertOpenRequest
			{
				AssignmentGroupId = request.AssignmentGroupId,
				DedupKey = dedupKey,
				Data = request.Data ?? new JsonObject(),
				Severity = severity
			},
			cancellationToken).ConfigureAwait(false);

		OpenAlertResponse response = new()
		{
			Alert = Responses.From(result.Alert),
			Created = result.Created,
			SeverityRaised = result.SeverityRaised
		};

		return result.Created
			? TypedResults.Created($"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/alerts/{result.Alert.Id}", response)
			: TypedResults.Ok(response);
	}

	private static async Task<Results<Ok<AlertStatusChangeResponse>, NotFound, ProblemHttpResult>> AcknowledgeAsync(
		Guid id,
		HttpContext context,
		[FromServices] IOpsRotaPlusAlertService service,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		AlertActor actor = await ActorAsync(context, data, cancellationToken).ConfigureAwait(false);

		return await service.AcknowledgeAsync(id, actor, cancellationToken).ConfigureAwait(false) switch
		{
			null => TypedResults.NotFound(),
			AlertStatus.Resolved => Resolved(),
			{ } before => TypedResults.Ok(new AlertStatusChangeResponse { PreviousStatus = before.ToString() })
		};
	}

	private static async Task<Results<Ok<AlertStatusChangeResponse>, NotFound>> ResolveAsync(
		Guid id,
		HttpContext context,
		[FromServices] IOpsRotaPlusAlertService service,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		AlertActor actor = await ActorAsync(context, data, cancellationToken).ConfigureAwait(false);

		return await service.ResolveAsync(id, actor, cancellationToken).ConfigureAwait(false) is { } before
			? TypedResults.Ok(new AlertStatusChangeResponse { PreviousStatus = before.ToString() })
			: TypedResults.NotFound();
	}

	private static async Task<Results<NoContent, NotFound, ValidationProblem, ProblemHttpResult>> ReassignAsync(
		Guid id,
		[FromBody] ReassignAlertRequest request,
		HttpContext context,
		[FromServices] IOpsRotaPlusAlertService service,
		[FromServices] IOpsRotaPlusAlertQueries queries,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		await RequirePageableGroupAsync(errors, request.AssignmentGroupId, data, cancellationToken).ConfigureAwait(false);

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		AlertActor actor = await ActorAsync(context, data, cancellationToken).ConfigureAwait(false);

		if (await service.ReassignAsync(id, request.AssignmentGroupId, actor, cancellationToken).ConfigureAwait(false))
		{
			return TypedResults.NoContent();
		}

		return await IsResolvedAsync(id, queries, cancellationToken).ConfigureAwait(false) ? Resolved() : TypedResults.NotFound();
	}

	private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> RefreshDeadlineAsync(
		Guid id,
		[FromServices] IOpsRotaPlusAlertService service,
		[FromServices] IOpsRotaPlusAlertQueries queries,
		CancellationToken cancellationToken)
	{
		if (await service.RefreshDeadlineAsync(id, cancellationToken).ConfigureAwait(false))
		{
			return TypedResults.NoContent();
		}

		return await IsResolvedAsync(id, queries, cancellationToken).ConfigureAwait(false) ? Resolved() : TypedResults.NotFound();
	}

	private static async Task<Results<NoContent, NotFound, ValidationProblem, ProblemHttpResult>> LinkTicketAsync(
		Guid id,
		[FromBody] LinkTicketRequest request,
		HttpContext context,
		[FromServices] IOpsRotaPlusAlertService service,
		[FromServices] IOpsRotaPlusAlertQueries queries,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireText("ticketReference", request.TicketReference);

		if (request.TicketReference is { Length: > MAX_TICKET_REFERENCE_LENGTH })
		{
			errors.Add("ticketReference", $"The value is longer than {MAX_TICKET_REFERENCE_LENGTH.ToString(CultureInfo.InvariantCulture)} characters.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		AlertActor actor = await ActorAsync(context, data, cancellationToken).ConfigureAwait(false);

		if (await service.LinkTicketAsync(id, request.TicketReference, actor, cancellationToken).ConfigureAwait(false))
		{
			return TypedResults.NoContent();
		}

		return await IsResolvedAsync(id, queries, cancellationToken).ConfigureAwait(false) ? Resolved() : TypedResults.NotFound();
	}

	private static List<TEnum>? Names<TEnum>(RequestErrors errors, string member, string[]? values)
		where TEnum : struct, Enum
		=> values is { Length: > 0 }
			? [.. values.Select(value => errors.Name<TEnum>(member, value)).OfType<TEnum>()]
			: null;

	// A missing or inactive group has nobody to page, so an alert there would be lost.
	private static async Task RequirePageableGroupAsync(
		RequestErrors errors,
		Guid assignmentGroupId,
		IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		if (assignmentGroupId == Guid.Empty
			|| await data.GetAssignmentGroupByIdAsync(assignmentGroupId, cancellationToken).ConfigureAwait(false) is not { IsActive: true })
		{
			errors.Add("assignmentGroupId", "There is no active assignment group with this identifier.");
		}
	}

	// The actor filter has refused a request without the claim before this runs.
	private static async Task<AlertActor> ActorAsync(HttpContext context, IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
	{
		string name = CallerIdentity.Name(context)!;
		User? user = name.Length > MAX_USER_ID_LENGTH
			? null
			: await data.GetUserByExternalIdAsync(name, cancellationToken).ConfigureAwait(false);

		return new AlertActor { UserId = user?.Id, Name = name };
	}

	private static async Task<bool> IsResolvedAsync(Guid id, IOpsRotaPlusAlertQueries queries, CancellationToken cancellationToken)
		=> (await queries.GetDetailsAsync(id, cancellationToken).ConfigureAwait(false))?.Alert.Status == AlertStatus.Resolved;

	private static ProblemHttpResult Resolved()
		=> TypedResults.Problem(title: "The alert is resolved.", statusCode: StatusCodes.Status409Conflict);
}
