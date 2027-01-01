// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.LogMgmt.Api.Endpoints;

/// <summary>
/// The routes of legal holds and partitions. A caller who may read only some applications sees only the holds of those,
/// may not place or release a hold and may not list the partitions. There is no route that deletes a hold.
/// </summary>
internal static class LogHoldEndpoints
{
	private const int MAXIMUM_REASON_LENGTH = 1000;

	/// <summary>Maps the routes.</summary>
	/// <param name="group">The group of the log API.</param>
	public static void Map(RouteGroupBuilder group)
	{
		RouteGroupBuilder holds = group.MapGroup(string.Empty).RequireAuthorization(LogMgmtApiPolicyNames.HOLDS);
		_ = holds.MapGet("holds", ListAsync);
		_ = holds.MapPost("holds", PlaceAsync);
		_ = holds.MapPost("holds/{id:guid}/release", ReleaseAsync);
		_ = holds.MapGet("partitions", ListPartitionsAsync);
	}

	private static async Task<IResult> ListAsync(
		HttpContext context,
		ILogRetentionStore store,
		CancellationToken cancellationToken,
		bool includeReleased = false)
	{
		LogQueryAccess access = await AccessAsync(context, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<LogLegalHold> holds = await store.ListHoldsAsync(includeReleased, cancellationToken).ConfigureAwait(false);

		return TypedResults.Ok<IReadOnlyList<LogHoldResponse>>([.. holds.Where(hold => Sees(access, hold.ApplicationId)).Select(Response)]);
	}

	private static async Task<IResult> PlaceAsync(
		LogHoldRequest request,
		HttpContext context,
		ILogRetentionStore store,
		CancellationToken cancellationToken)
	{
		if (Actor(context) is not { } actor)
		{
			return Unnamed();
		}

		if (request.From is not { } from || request.To is not { } to || to <= from)
		{
			return BadRequest("A hold needs a start and a later end.");
		}

		if (!IsReason(request.Reason))
		{
			return BadRequest($"A hold needs a reason of at most {MAXIMUM_REASON_LENGTH} characters.");
		}

		if (request.ApplicationId == Guid.Empty)
		{
			return BadRequest("The application id is empty; leave it out for all applications.");
		}

		// A hold keeps whole months of every application, whichever application it names.
		if ((await AccessAsync(context, cancellationToken).ConfigureAwait(false)).ApplicationIds is not null)
		{
			return Forbidden("Placing a hold needs the right to read all applications.");
		}

		LogHoldPlacement placement;
		try
		{
			placement = await store.PlaceHoldAsync(request.ApplicationId, from, to, request.Reason!, actor, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException exception)
		{
			return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
		}

		return TypedResults.Ok(new LogHoldPlacementResponse
		{
			Hold = Response(placement.Hold),
			DroppedMonths = placement.DroppedMonths,
			DetachedMonths = placement.DetachedMonths,
		});
	}

	private static async Task<IResult> ReleaseAsync(
		Guid id,
		LogHoldReleaseRequest request,
		HttpContext context,
		ILogRetentionStore store,
		CancellationToken cancellationToken)
	{
		if (Actor(context) is not { } actor)
		{
			return Unnamed();
		}

		if (!IsReason(request.Reason))
		{
			return BadRequest($"A release needs a reason of at most {MAXIMUM_REASON_LENGTH} characters.");
		}

		// Refused before the hold is read, so the answer tells nothing of the holds that exist.
		if ((await AccessAsync(context, cancellationToken).ConfigureAwait(false)).ApplicationIds is not null)
		{
			return Forbidden("Releasing a hold needs the right to read all applications.");
		}

		if (await store.GetHoldAsync(id, cancellationToken).ConfigureAwait(false) is null)
		{
			return TypedResults.NotFound();
		}

		return await store.ReleaseHoldAsync(id, request.Reason!, actor, cancellationToken).ConfigureAwait(false)
			? TypedResults.NoContent()
			: TypedResults.Problem("The hold is released already.", statusCode: StatusCodes.Status409Conflict);
	}

	private static async Task<IResult> ListPartitionsAsync(HttpContext context, ILogRetentionStore store, CancellationToken cancellationToken)
	{
		// The list covers the months of every application, with their sizes and holds.
		if ((await AccessAsync(context, cancellationToken).ConfigureAwait(false)).ApplicationIds is not null)
		{
			return Forbidden("The partition list needs the right to read all applications.");
		}

		IReadOnlyList<LogPartitionStatus> partitions = await store.ListPartitionsAsync(cancellationToken).ConfigureAwait(false);

		return TypedResults.Ok<IReadOnlyList<LogPartitionResponse>>(
		[
			.. partitions.Select(static partition => new LogPartitionResponse
			{
				Name = partition.Name,
				From = partition.From,
				To = partition.To,
				SizeBytes = partition.SizeBytes,
				Held = partition.IsHeld,
				Detached = partition.IsDetached,
				DetachPending = partition.IsDetachPending,
				Indexed = partition.IsIndexed,
			}),
		]);
	}

	private static Task<LogQueryAccess> AccessAsync(HttpContext context, CancellationToken cancellationToken)
		=> context.RequestServices.GetRequiredService<ILogQueryAuthorizer>().GetAccessAsync(context.User, cancellationToken);

	// A hold on all applications is for a caller who may read all of them.
	private static bool Sees(LogQueryAccess access, Guid? applicationId)
		=> access.ApplicationIds is null || (applicationId is { } id && access.Allows(id));

	private static string? Actor(HttpContext context)
		=> LogActor.Name(context.User)
			?? (context.RequestServices.GetRequiredService<LogMgmtApiOptions>().DisableAuthorization ? "anonymous" : null);

	private static bool IsReason(string? reason)
		=> !string.IsNullOrWhiteSpace(reason) && reason.Length <= MAXIMUM_REASON_LENGTH;

	private static LogHoldResponse Response(LogLegalHold hold) => new()
	{
		Id = hold.Id,
		ApplicationId = hold.ApplicationId,
		From = hold.From,
		To = hold.To,
		Reason = hold.Reason,
		PlacedAt = hold.PlacedAt,
		PlacedBy = hold.PlacedBy,
		ReleasedAt = hold.ReleasedAt,
		ReleasedBy = hold.ReleasedBy,
		ReleaseReason = hold.ReleaseReason,
	};

	private static ProblemHttpResult BadRequest(string detail) => TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest);

	private static ProblemHttpResult Forbidden(string detail) => TypedResults.Problem(detail, statusCode: StatusCodes.Status403Forbidden);

	private static ProblemHttpResult Unnamed() => Forbidden("The caller has no subject, name or client id to record.");
}
