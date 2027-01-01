// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

// Overrides move pages to somebody else. So the respond right only reaches one's own shifts, and nobody can hand over to
// a person who is switched off or has no address of their own.
internal static partial class OverrideEndpoints
{
	private const string LOG_CATEGORY = "GoldBull.OpsRotaPlus.Api.Overrides";

	private const int MAX_REASON_LENGTH = 1000;

	private static readonly NotificationType[] _personalChannels = [NotificationType.Email, NotificationType.Sms, NotificationType.PushNotification];

	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup("/overrides").WithTags("Overrides");
		group.MapGet("/", ListAsync).WithName("ListOverrides").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapGet("/{id:guid}", GetAsync).WithName("GetOverride").RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);
		group.MapPost("/", CreateAsync).WithName("CreateOverride").RequireAuthorization(OpsRotaPlusApiPolicyNames.RESPOND).ProducesProblem(StatusCodes.Status409Conflict);
		group.MapDelete("/{id:guid}", CancelAsync).WithName("CancelOverride").RequireAuthorization(OpsRotaPlusApiPolicyNames.RESPOND)
			.ProducesProblem(StatusCodes.Status409Conflict);
	}

	private static async Task<Results<Ok<ListResponse<OverrideResponse>>, ValidationProblem>> ListAsync(
		Guid? assignmentGroupId,
		DateTimeOffset? from,
		DateTimeOffset? to,
		bool? includeCancelled,
		int? skip,
		int? take,
		[FromServices] IOpsRotaPlusOverrideStore overrides,
		CancellationToken cancellationToken)
	{
		RequestErrors errors = new();
		errors.RequireIdentifier("assignmentGroupId", assignmentGroupId);

		if (from is null || to is null || to <= from)
		{
			errors.Add("to", "Give from and to, with to after from.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		IReadOnlyList<OnCallOverride> found = await overrides
			.ListAsync(from!.Value.UtcDateTime, to!.Value.UtcDateTime, assignmentGroupId, includeCancelled ?? false, cancellationToken)
			.ConfigureAwait(false);

		return Paging.Page(found.OrderBy(static item => item.StartTime).ThenBy(static item => item.Id), skip, take, Responses.From);
	}

	private static async Task<Results<Ok<OverrideResponse>, NotFound>> GetAsync(Guid id, [FromServices] IOpsRotaPlusOverrideStore overrides, CancellationToken cancellationToken)
		=> await overrides.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } found
			? TypedResults.Ok(Responses.From(found))
			: TypedResults.NotFound();

	private static async Task<Results<Created<CreatedResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
		[FromBody] CreateOverrideRequest request,
		HttpContext context,
		[FromServices] IOpsRotaPlusOverrideStore overrides,
		[FromServices] IOpsRotaPlusDataOperations data,
		[FromServices] IOpsRotaPlusContactResolver contacts,
		[FromServices] IOpsRotaPlusHandOverNotifier notifier,
		CancellationToken cancellationToken)
	{
		TimeProvider clock = context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;
		RequestErrors errors = new();
		errors.RequireIdentifier("assignmentGroupId", request.AssignmentGroupId);
		errors.RequireIdentifier("replacedUserId", request.ReplacedUserId);
		errors.RequireIdentifier("userId", request.UserId);

		if (request.UserId == request.ReplacedUserId)
		{
			errors.Add("userId", "The new user must not be the replaced one.");
		}

		if (request.EndTime <= request.StartTime)
		{
			errors.Add("endTime", "The end must be after the start.");
		}
		else if (request.EndTime <= clock.GetUtcNow())
		{
			errors.Add("endTime", "The end must not be in the past.");
		}

		if (request.Reason?.Length > MAX_REASON_LENGTH)
		{
			errors.Add("reason", "The reason has at most 1000 characters.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		if (!await MayHandOverAsync(context, data, request.ReplacedUserId, cancellationToken).ConfigureAwait(false))
		{
			return Forbidden("Only a manager hands over the shifts of another user or of a whole group.");
		}

		if (!await CallerUser.IsGrantedAsync(context, OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(false)
			&& !await HasShiftToTheEndAsync(data, request, cancellationToken).ConfigureAwait(false))
		{
			return Forbidden("Hand over only up to the end of a shift of yours in this group.");
		}

		if (await data.GetAssignmentGroupByIdAsync(request.AssignmentGroupId, cancellationToken).ConfigureAwait(false) is null)
		{
			errors.Add("assignmentGroupId", "There is no such assignment group.");
		}

		if (request.ReplacedUserId is { } replaced && await data.GetUserByIdAsync(replaced, cancellationToken).ConfigureAwait(false) is null)
		{
			errors.Add("replacedUserId", "There is no such user.");
		}

		if (await data.GetUserByIdAsync(request.UserId, cancellationToken).ConfigureAwait(false) is not { IsActive: true })
		{
			errors.Add("userId", "The new user must be an active user.");
		}
		else if (!await HasPersonalAddressAsync(contacts, request.UserId, cancellationToken).ConfigureAwait(false))
		{
			errors.Add("userId", "The new user has no address for e-mail, SMS or push.");
		}

		if (errors.Any)
		{
			return errors.ToProblem();
		}

		Guid id;

		try
		{
			id = await overrides.CreateAsync(
				new OnCallOverrideCreateRequest
				{
					AssignmentGroupId = request.AssignmentGroupId,
					ReplacedUserId = request.ReplacedUserId,
					UserId = request.UserId,
					StartTime = request.StartTime.UtcDateTime,
					EndTime = request.EndTime.UtcDateTime,
					Reason = request.Reason
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (OnCallOverrideConflictException conflict)
		{
			return TypedResults.Problem(
				title: conflict.Conflict == OnCallOverrideConflict.Chain
					? "One person would be replaced and replacing at the same time."
					: "The override overlaps another one of the group.",
				statusCode: StatusCodes.Status409Conflict);
		}

		await NotifyAsync(context, notifier, new HandOverNotice { OverrideId = id, RecipientIds = [request.UserId] }).ConfigureAwait(false);

		return TypedResults.Created($"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}/overrides/{id}", new CreatedResponse { Id = id });
	}

	private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> CancelAsync(
		Guid id,
		HttpContext context,
		[FromServices] IOpsRotaPlusOverrideStore overrides,
		[FromServices] IOpsRotaPlusDataOperations data,
		[FromServices] IOpsRotaPlusHandOverNotifier notifier,
		CancellationToken cancellationToken)
	{
		if (await overrides.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } found)
		{
			return TypedResults.NotFound();
		}

		if (!await MayHandOverAsync(context, data, found.ReplacedUserId, cancellationToken).ConfigureAwait(false))
		{
			return Forbidden("Only the replaced user or a manager cancels an override.");
		}

		// Cancelling a period that is over would change the past and tell people about something that no longer matters.
		TimeProvider clock = context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;

		if (found.EndTime <= clock.GetUtcNow().UtcDateTime)
		{
			return TypedResults.Problem(title: "The override has already ended.", statusCode: StatusCodes.Status409Conflict);
		}

		User? caller = await CallerUser.FindAsync(context, data, cancellationToken).ConfigureAwait(false);

		if (!await overrides.CancelAsync(id, cancellationToken).ConfigureAwait(false))
		{
			return TypedResults.Problem(title: "The override is already cancelled.", statusCode: StatusCodes.Status409Conflict);
		}

		// The other party: whoever of the two did not cancel.
		Guid[] others = [.. new[] { found.ReplacedUserId, found.UserId }.OfType<Guid>().Where(userId => userId != caller?.Id)];
		await NotifyAsync(context, notifier, new HandOverNotice { OverrideId = id, RecipientIds = others, Cancelled = true }).ConfigureAwait(false);

		return TypedResults.NoContent();
	}

	// The change is stored, so a notice that cannot be started does not fail the request: the override then shows as not
	// notified. The text of the failure is left out, as it may quote an address.
	private static async Task NotifyAsync(HttpContext context, IOpsRotaPlusHandOverNotifier notifier, HandOverNotice notice)
	{
		try
		{
			// A caller who goes away must not stop the notice.
			await notifier.NotifyAsync(notice, CancellationToken.None).ConfigureAwait(false);
		}
#pragma warning disable CA1031 // Whatever failed, the override stays.
		catch (Exception failure)
#pragma warning restore CA1031
		{
			ILogger logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(LOG_CATEGORY);
			LogNotNotified(logger, notice.OverrideId, failure.GetType().Name);
		}
	}

	// A manager may always; anybody else only for themselves.
	private static async Task<bool> MayHandOverAsync(HttpContext context, IOpsRotaPlusDataOperations data, Guid? replacedUserId, CancellationToken cancellationToken)
		=> await CallerUser.IsGrantedAsync(context, OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(false)
			|| (replacedUserId is { } replaced
				&& await CallerUser.FindAsync(context, data, cancellationToken).ConfigureAwait(false) is { } caller
				&& caller.Id == replaced);

	// Naming oneself is not enough: an override for a time one does not work changes no page, yet it keeps the new person
	// from handing over in that group and time.
	private static async Task<bool> HasShiftToTheEndAsync(IOpsRotaPlusDataOperations data, CreateOverrideRequest request, CancellationToken cancellationToken)
	{
		IReadOnlyList<ShiftRoster> shifts = await data
			.GetShiftRostersByUserAsync(request.ReplacedUserId!.Value, request.StartTime.UtcDateTime, request.EndTime.UtcDateTime, cancellationToken)
			.ConfigureAwait(false);

		return shifts.Any(shift => shift.AssignmentGroupId == request.AssignmentGroupId && shift.EndTime >= request.EndTime.UtcDateTime);
	}

	private static async Task<bool> HasPersonalAddressAsync(IOpsRotaPlusContactResolver contacts, Guid userId, CancellationToken cancellationToken)
	{
		foreach (NotificationType channel in _personalChannels)
		{
			if (await contacts.ResolveUserAddressAsync(userId, channel, cancellationToken).ConfigureAwait(false) is not null)
			{
				return true;
			}
		}

		return false;
	}

	private static ProblemHttpResult Forbidden(string title) => TypedResults.Problem(title: title, statusCode: StatusCodes.Status403Forbidden);

	[LoggerMessage(Level = LogLevel.Warning, Message = "Override {OverrideId} is stored, but its notice could not be started: {Failure}.")]
	private static partial void LogNotNotified(ILogger logger, Guid overrideId, string failure);
}
