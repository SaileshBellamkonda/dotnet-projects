// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Threading.RateLimiting;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

// The anonymous calendar feed. The token is a secret: it goes into no log, no tag and no answer. Every feed that does not
// work gets one answer, so that an answer says nothing about why.
internal static partial class CalendarEndpoints
{
	private const string ROUTE = "/calendar/{token}.ics";

	private const string LOG_CATEGORY = "GoldBull.OpsRotaPlus.Api.Calendar";

	private const string PLAIN_TEXT = "text/plain; charset=utf-8";

	private const int DAYS_BACK = 30;

	private const int DAYS_AHEAD = 90;

	// The tags under which request instrumentation keeps the path.
	private static readonly string[] _pathTags = ["url.path", "url.full", "http.target", "http.url"];

	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup(string.Empty)
			.AllowAnonymous()
			.ExcludeFromDescription()
			.AddEndpointFilter(ProtectAsync);
		group.MapGet(ROUTE, GetAsync).WithName("GetCalendar");
	}

	private static async ValueTask<object?> ProtectAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
	{
		HttpContext http = context.HttpContext;
		HideToken(Activity.Current);

		IHeaderDictionary headers = http.Response.Headers;
		headers.CacheControl = "private, no-cache";
		headers["Referrer-Policy"] = "no-referrer";
		headers.XContentTypeOptions = "nosniff";

		using RateLimitLease lease = http.RequestServices.GetRequiredKeyedService<AnonymousRateLimiter>(AnonymousRateLimiter.CALENDAR).Acquire(http);

		if (!lease.IsAcquired)
		{
			if (lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
			{
				headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			}

			return TypedResults.Content("Too many requests.", PLAIN_TEXT, statusCode: StatusCodes.Status429TooManyRequests);
		}

		try
		{
			return await next(context).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
		{
			return TypedResults.StatusCode(StatusCodes.Status499ClientClosedRequest);
		}
#pragma warning disable CA1031 // An unhandled exception would be logged by the server together with the path, which holds the token.
		catch (Exception failure)
#pragma warning restore CA1031
		{
			LogFailed(http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(LOG_CATEGORY), failure.GetType().Name);
			return TypedResults.Content("The calendar is not available.", PLAIN_TEXT, statusCode: StatusCodes.Status500InternalServerError);
		}
	}

	private static async Task<IResult> GetAsync(
		string token,
		HttpContext context,
		[FromServices] IOpsRotaPlusCalendarFeedStore feeds,
		[FromServices] IOpsRotaPlusDataOperations data,
		[FromServices] IOpsRotaPlusOverrideStore overrides,
		CancellationToken cancellationToken)
	{
		if (CalendarToken.Hash(token) is not { } hash
			|| await feeds.FindByHashAsync(hash, cancellationToken).ConfigureAwait(false) is not { RevokedAt: null } feed
			|| await data.GetUserByExternalIdAsync(feed.CreatedBy, cancellationToken).ConfigureAwait(false) is not { IsActive: true })
		{
			return Gone();
		}

		TimeProvider clock = context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;
		DateTime now = clock.GetUtcNow().UtcDateTime;
		DateTime from = now.AddDays(-DAYS_BACK);
		DateTime to = now.AddDays(DAYS_AHEAD);
		IReadOnlyList<CalendarEvent>? events = feed.SubjectKind == CalendarFeedSubjectKind.User
			? await OfUserAsync(feed.SubjectId, from, to, data, overrides, cancellationToken).ConfigureAwait(false)
			: await OfGroupAsync(feed.SubjectId, from, to, data, overrides, cancellationToken).ConfigureAwait(false);

		return events is null
			? Gone()
			: TypedResults.Content(CalendarWriter.Write(events, clock), CalendarWriter.CONTENT_TYPE);
	}

	// The times a person is on call, in every group they have a shift or a hand-over in. Null for one who is switched off.
	private static async Task<IReadOnlyList<CalendarEvent>?> OfUserAsync(
		Guid userId,
		DateTime from,
		DateTime to,
		IOpsRotaPlusDataOperations data,
		IOpsRotaPlusOverrideStore overrides,
		CancellationToken cancellationToken)
	{
		if (await data.GetUserByIdAsync(userId, cancellationToken).ConfigureAwait(false) is not { IsActive: true })
		{
			return null;
		}

		IReadOnlyList<ShiftRoster> shifts = await data.GetShiftRostersByUserAsync(userId, from, to, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<OnCallOverride> handOvers = await overrides.ListAsync(from, to, cancellationToken: cancellationToken).ConfigureAwait(false);
		IEnumerable<Guid> groups = shifts.Select(static shift => shift.AssignmentGroupId)
			.Concat(handOvers.Where(item => item.UserId == userId).Select(static item => item.AssignmentGroupId))
			.Distinct()
			.Order();
		List<CalendarEvent> events = [];

		foreach (Guid groupId in groups)
		{
			if (await data.GetAssignmentGroupByIdAsync(groupId, cancellationToken).ConfigureAwait(false) is not { } group)
			{
				continue;
			}

			IReadOnlyList<OnCallStretch> stretches = await RotaSchedule.LoadAsync(groupId, from, to, data, overrides, cancellationToken).ConfigureAwait(false);

			events.AddRange(stretches
				.Where(stretch => stretch.UserId == userId)
				.Select(stretch => Event(stretch, $"On call in {group.GroupName}")));
		}

		return events;
	}

	// Everybody on call in a group. Null for a group that is gone.
	private static async Task<IReadOnlyList<CalendarEvent>?> OfGroupAsync(
		Guid groupId,
		DateTime from,
		DateTime to,
		IOpsRotaPlusDataOperations data,
		IOpsRotaPlusOverrideStore overrides,
		CancellationToken cancellationToken)
	{
		if (await data.GetAssignmentGroupByIdAsync(groupId, cancellationToken).ConfigureAwait(false) is not { } group)
		{
			return null;
		}

		IReadOnlyList<OnCallStretch> stretches = await RotaSchedule.LoadAsync(groupId, from, to, data, overrides, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<User> users = stretches.Count == 0
			? []
			: await data.GetUsersByIdsAsync(stretches.Select(static stretch => stretch.UserId).Distinct(), cancellationToken).ConfigureAwait(false);
		Dictionary<Guid, string?> names = users.ToDictionary(static user => user.Id, static user => user.FullName);

		// The full name or nothing: the user id of a person is often their mail address.
		return [.. stretches.Select(stretch => Event(
			stretch,
			$"{(names.GetValueOrDefault(stretch.UserId) is { } name && !string.IsNullOrWhiteSpace(name) ? name : "Somebody")} on call in {group.GroupName}"))];
	}

	private static CalendarEvent Event(OnCallStretch stretch, string summary)
		=> new(stretch.Override?.Id ?? stretch.Shift!.Id, stretch.Start, stretch.End, summary);

	private static ContentHttpResult Gone() => TypedResults.Content("This calendar feed does not exist.", PLAIN_TEXT, statusCode: StatusCodes.Status404NotFound);

	private static void HideToken(Activity? activity)
	{
		if (activity is null)
		{
			return;
		}

		foreach (string tag in _pathTags)
		{
			if (activity.GetTagItem(tag) is not null)
			{
				activity.SetTag(tag, $"{OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH}{ROUTE}");
			}
		}
	}

	[LoggerMessage(Level = LogLevel.Error, Message = "A calendar feed could not be served: {Failure}.")]
	private static partial void LogFailed(ILogger logger, string failure);
}
