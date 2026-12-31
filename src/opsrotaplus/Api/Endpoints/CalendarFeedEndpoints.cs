// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

// Managing the calendar feeds. A feed is read without signing in, so whoever creates one hands out what it shows: one's
// own feed needs the read right only, anything else the right to manage.
internal static class CalendarFeedEndpoints
{
	private const string USER = "user";

	private const string GROUP = "group";

	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/calendar-feeds").WithTags("Calendar feeds");
		group.MapGet("/", ListAsync).WithName("ListCalendarFeeds").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPost("/", CreateAsync).WithName("CreateCalendarFeed").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ)
			.ProducesProblem(StatusCodes.Status503ServiceUnavailable);
		group.MapDelete("/{id:guid}", RevokeAsync).WithName("RevokeCalendarFeed").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ)
			.ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<ListResponse<CalendarFeedResponse>>, ValidationProblem>> ListAsync(
		int? skip,
		int? take,
		HttpContext context,
		[FromServices] IOpsRotaPlusCalendarFeedStore feeds,
		CancellationToken cancellationToken)
	{
		bool all = await CallerUser.IsGrantedAsync(context, OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(false);
		string? createdBy = all ? null : CallerIdentity.Name(context);

		// A caller without a name created nothing, and must not fall through to the list of everybody.
		IReadOnlyList<CalendarFeed> found = all || createdBy is not null
			? await feeds.ListAsync(createdBy, cancellationToken).ConfigureAwait(false)
			: [];

		return Paging.Page(found.OrderBy(static feed => feed.CreatedAt).ThenBy(static feed => feed.Id), skip, take, Responses.From);
	}

	private static async Task<Results<Created<CreatedCalendarFeedResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
		[FromBody] CreateCalendarFeedRequest request,
		HttpContext context,
		[FromServices] IOpsRotaPlusCalendarFeedStore feeds,
		[FromServices] IOpsRotaPlusDataOperations data,
		[FromServices] OpsRotaPlusApiOptions options,
		CancellationToken cancellationToken)
	{
		CalendarFeedSubjectKind? kind = request.SubjectKind switch
		{
			USER => CalendarFeedSubjectKind.User,
			GROUP => CalendarFeedSubjectKind.Group,
			_ => null
		};
		RequestErrors errors = new();
		errors.RequireIdentifier("subjectId", request.SubjectId);

		if (kind is null)
		{
			errors.Add("subjectKind", "Give user or group.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		// A feed stops working when its creator is switched off, so only a user of the rota can be one.
		if (await CallerUser.FindAsync(context, data, cancellationToken).ConfigureAwait(false) is not { } caller)
		{
			return Forbidden("Only an active user of the rota creates a calendar feed.");
		}

		if ((kind != CalendarFeedSubjectKind.User || request.SubjectId != caller.Id)
			&& !await CallerUser.IsGrantedAsync(context, OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(false))
		{
			return Forbidden("Only a manager creates a feed of a group or of another user.");
		}

		bool exists = kind == CalendarFeedSubjectKind.User
			? await data.GetUserByIdAsync(request.SubjectId, cancellationToken).ConfigureAwait(false) is { IsActive: true }
			: await data.GetAssignmentGroupByIdAsync(request.SubjectId, cancellationToken).ConfigureAwait(false) is not null;

		if (!exists)
		{
			errors.Add("subjectId", "There is no such active user or assignment group.");
			return errors.ToProblem();
		}

		if (options.PublicBaseAddress is not { } baseAddress)
		{
			return TypedResults.Problem(title: "This host has no public address for calendar feeds.", statusCode: StatusCodes.Status503ServiceUnavailable);
		}

		string token = CalendarToken.Create();
		Guid id = await feeds.CreateAsync(
			new CalendarFeedCreateRequest { TokenHash = CalendarToken.Hash(token)!, SubjectKind = kind!.Value, SubjectId = request.SubjectId },
			cancellationToken).ConfigureAwait(false);

		// The one answer that holds the secret; nothing on the way may keep it.
		context.Response.Headers.CacheControl = "no-store";

		return TypedResults.Created(
			(string?)null,
			new CreatedCalendarFeedResponse
			{
				Id = id,
				Address = new Uri($"{baseAddress.AbsoluteUri.TrimEnd('/')}{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/calendar/{token}.ics")
			});
	}

	private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> RevokeAsync(
		Guid id,
		HttpContext context,
		[FromServices] IOpsRotaPlusCalendarFeedStore feeds,
		CancellationToken cancellationToken)
	{
		if (await feeds.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } feed)
		{
			return TypedResults.NotFound();
		}

		if (!string.Equals(feed.CreatedBy, CallerIdentity.Name(context), StringComparison.Ordinal)
			&& !await CallerUser.IsGrantedAsync(context, OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(false))
		{
			return Forbidden("Only its creator or a manager revokes a calendar feed.");
		}

		return await feeds.RevokeAsync(id, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.Problem(title: "The calendar feed is already revoked.", statusCode: StatusCodes.Status409Conflict);
	}

	private static ProblemHttpResult Forbidden(string title) => TypedResults.Problem(title: title, statusCode: StatusCodes.Status403Forbidden);
}
