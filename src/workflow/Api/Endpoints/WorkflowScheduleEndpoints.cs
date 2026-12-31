// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;
using GoldBull.Workflow.Schedules;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Maps the schedule endpoints onto a task-hub-scoped route group: listing, reading, changing and previewing the
/// schedules that start workflows, and starting their instances by hand.
/// </summary>
/// <remarks>
/// A hub whose store does not implement <see cref="IWorkflowScheduleStore"/> answers <c>501</c>; the hub is checked
/// first, so an unknown one is <c>404</c>. A caller restricted to some workflow names gets the schedules of those names
/// only.
/// </remarks>
internal static partial class WorkflowScheduleEndpoints
{
	/// <summary>Maps every schedule endpoint under the task-hub group.</summary>
	/// <param name="group">The <c>{taskHub}</c>-scoped route group.</param>
	/// <returns>The group, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
	public static RouteGroupBuilder MapWorkflowScheduleEndpoints(this RouteGroupBuilder group)
	{
		ArgumentNullException.ThrowIfNull(group);

		group.MapScheduleList();
		group.MapScheduleCreate();
		group.MapScheduleRead();
		group.MapScheduleUpdate();
		group.MapScheduleDelete();
		group.MapSchedulePause();
		group.MapScheduleResume();
		group.MapStoredSchedulePreview();
		group.MapDefinitionPreview();
		group.MapScheduleTrigger();
		group.MapScheduleBackfill();

		return group;
	}

	private static void MapScheduleList(this RouteGroupBuilder group)
		=> group.MapGet("/schedules", static async Task<Results<Ok<WorkflowScheduleQueryResult>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string? name,
				int? pageSize,
				string? continuationToken,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveSchedules(taskHub) is not { } schedules)
				{
					return context.LacksScheduleStore(taskHub) ? ScheduleFacetUnavailable() : TypedResults.NotFound();
				}

				(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
				if (!canServe)
				{
					return WorkflowEndpoints.NameFilteringUnavailable();
				}

				try
				{
					return TypedResults.Ok(await schedules.QuerySchedulesAsync(
						new WorkflowScheduleQuery
						{
							WorkflowNamePattern = name,
							PageSize = WorkflowEndpoints.ClampPageSize(pageSize),
							ContinuationToken = continuationToken,
							AllowedNamePatterns = allowedNamePatterns,
						},
						cancellationToken).ConfigureAwait(false));
				}
				catch (WorkflowStoreException exception) when (!string.IsNullOrEmpty(continuationToken) && exception is not TransientWorkflowStoreException)
				{
					// A token the store did not issue is the request's fault. The store's own message is not passed on.
					return Refused("The continuation token is not valid.");
				}
			})
			.WithName("ListSchedules")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Lists the schedules, ordered by id.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_READ);

	private static void MapScheduleCreate(this RouteGroupBuilder group)
		=> group.MapPost("/schedules", static async Task<Results<Created<WorkflowSchedule>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				WorkflowScheduleDefinition definition,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveSchedules(taskHub) is not { } schedules)
				{
					return context.LacksScheduleStore(taskHub) ? ScheduleFacetUnavailable() : TypedResults.NotFound();
				}

				if (RefuseConnectorTest(definition.WorkflowName) is { } reserved)
				{
					return reserved;
				}

				if (await context.RefuseNameAsync(taskHub, definition.WorkflowName, cancellationToken).ConfigureAwait(false) is { } refusal)
				{
					return refusal;
				}

				definition = definition with
				{
					FairnessKey = await context.ResolveFairnessKeyAsync(taskHub, definition.FairnessKey, cancellationToken).ConfigureAwait(false),
				};

				try
				{
					WorkflowSchedule created = await schedules.CreateScheduleAsync(definition, context.Actor(), cancellationToken).ConfigureAwait(false);
					return TypedResults.Created(
						new Uri(WorkflowEndpoints.RouteFor(context, taskHub, $"schedules/{Uri.EscapeDataString(created.Definition.Id)}"), UriKind.Relative),
						created);
				}
				catch (ArgumentException exception)
				{
					return Refused(exception.Message);
				}
				catch (WorkflowScheduleAlreadyExistsException)
				{
					return Conflicting("A schedule with this id exists already.");
				}
				catch (WorkflowScheduleLimitExceededException)
				{
					return Conflicting($"The task hub holds its limit of {WorkflowScheduleLimits.MAX_SCHEDULES_PER_HUB} schedules.");
				}
			})
			.WithName("CreateSchedule")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithSummary("Creates a schedule.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_MANAGE);

	private static void MapScheduleRead(this RouteGroupBuilder group)
		=> group.MapGet("/schedules/{scheduleId}", static async Task<Results<Ok<WorkflowSchedule>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string scheduleId,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveSchedules(taskHub) is not { } schedules)
				{
					return context.LacksScheduleStore(taskHub) ? ScheduleFacetUnavailable() : TypedResults.NotFound();
				}

				// The one read is judged as it is answered.
				return await context.FoundAsync(
					taskHub,
					string.IsNullOrWhiteSpace(scheduleId) ? null : await schedules.GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false),
					cancellationToken).ConfigureAwait(false);
			})
			.WithName("GetSchedule")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Reads one schedule.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_READ);

	private static void MapScheduleUpdate(this RouteGroupBuilder group)
		=> group.MapPut("/schedules/{scheduleId}", static async Task<Results<Ok<WorkflowSchedule>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string scheduleId,
				UpdateWorkflowScheduleRequest request,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveSchedules(taskHub) is not { } schedules)
				{
					return context.LacksScheduleStore(taskHub) ? ScheduleFacetUnavailable() : TypedResults.NotFound();
				}

				if (request.Definition is null || !string.Equals(request.Definition.Id, scheduleId, StringComparison.Ordinal))
				{
					return Refused("The definition must be given, with the id of the schedule in the route.");
				}

				if (RefuseConnectorTest(request.Definition.WorkflowName) is { } reserved)
				{
					return reserved;
				}

				if (await context.RefuseNameAsync(taskHub, request.Definition.WorkflowName, cancellationToken).ConfigureAwait(false) is { } refusal)
				{
					return refusal;
				}

				(bool mayUse, long? checkedRevision) = await context.CheckScheduleAsync(schedules, taskHub, scheduleId, cancellationToken).ConfigureAwait(false);
				if (!mayUse)
				{
					return TypedResults.NotFound();
				}

				// The store writes over the revision the request names. For a restricted caller that must be the one whose name
				// was checked, or a change made in between, to a name the caller may not use, would be written over.
				if (checkedRevision is not null && checkedRevision != request.Revision)
				{
					return Changed();
				}

				string? fairnessKey = await context.ResolveFairnessKeyAsync(taskHub, request.Definition.FairnessKey, cancellationToken).ConfigureAwait(false);

				// A caller that may not choose a key cannot send the stored one back, so it stays unless the resolver names one.
				if (fairnessKey is null && !context.MayChooseFairnessKey())
				{
					fairnessKey = (await schedules.GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false))?.Definition.FairnessKey;
				}

				WorkflowScheduleDefinition definition = request.Definition with { FairnessKey = fairnessKey };

				try
				{
					return await context.FoundAsync(
						taskHub,
						await schedules.UpdateScheduleAsync(definition, request.Revision, context.Actor(), cancellationToken).ConfigureAwait(false),
						cancellationToken).ConfigureAwait(false);
				}
				catch (ArgumentException exception)
				{
					return Refused(exception.Message);
				}
				catch (WorkflowScheduleRevisionConflictException)
				{
					return Changed();
				}
			})
			.WithName("UpdateSchedule")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithSummary("Replaces the definition of a schedule.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_MANAGE);

	private static void MapScheduleDelete(this RouteGroupBuilder group)
		=> group.MapDelete("/schedules/{scheduleId}", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string scheduleId,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveSchedules(taskHub) is not { } schedules)
				{
					return context.LacksScheduleStore(taskHub) ? ScheduleFacetUnavailable() : TypedResults.NotFound();
				}

				(bool mayUse, long? checkedRevision) = await context.CheckScheduleAsync(schedules, taskHub, scheduleId, cancellationToken).ConfigureAwait(false);
				if (!mayUse)
				{
					return TypedResults.NotFound();
				}

				try
				{
					return await schedules.DeleteScheduleAsync(scheduleId, checkedRevision, cancellationToken).ConfigureAwait(false)
						? TypedResults.NoContent()
						: TypedResults.NotFound();
				}
				catch (WorkflowScheduleRevisionConflictException)
				{
					return Changed();
				}
			})
			.WithName("DeleteSchedule")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithSummary("Deletes a schedule. The instances it started are left alone.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_MANAGE);

	private static void MapSchedulePause(this RouteGroupBuilder group)
		=> group.MapPost("/schedules/{scheduleId}/pause", static async Task<Results<Ok<WorkflowSchedule>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string scheduleId,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveSchedules(taskHub) is not { } schedules)
				{
					return context.LacksScheduleStore(taskHub) ? ScheduleFacetUnavailable() : TypedResults.NotFound();
				}

				(bool mayUse, long? checkedRevision) = await context.CheckScheduleAsync(schedules, taskHub, scheduleId, cancellationToken).ConfigureAwait(false);
				if (!mayUse)
				{
					return TypedResults.NotFound();
				}

				try
				{
					return await context.FoundAsync(
						taskHub,
						await schedules.PauseScheduleAsync(scheduleId, context.Actor(), checkedRevision, cancellationToken).ConfigureAwait(false),
						cancellationToken).ConfigureAwait(false);
				}
				catch (WorkflowScheduleRevisionConflictException)
				{
					return Changed();
				}
			})
			.WithName("PauseSchedule")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithSummary("Pauses a schedule. Nothing that falls due during a pause is caught up.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_MANAGE);

	private static void MapScheduleResume(this RouteGroupBuilder group)
		=> group.MapPost("/schedules/{scheduleId}/resume", static async Task<Results<Ok<WorkflowSchedule>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string scheduleId,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveSchedules(taskHub) is not { } schedules)
				{
					return context.LacksScheduleStore(taskHub) ? ScheduleFacetUnavailable() : TypedResults.NotFound();
				}

				(bool mayUse, long? checkedRevision) = await context.CheckScheduleAsync(schedules, taskHub, scheduleId, cancellationToken).ConfigureAwait(false);
				if (!mayUse)
				{
					return TypedResults.NotFound();
				}

				if (await RefuseStoredConnectorTestAsync(schedules, scheduleId, cancellationToken).ConfigureAwait(false) is { } reserved)
				{
					return reserved;
				}

				try
				{
					return await context.FoundAsync(
						taskHub,
						await schedules.ResumeScheduleAsync(scheduleId, context.Actor(), checkedRevision, cancellationToken).ConfigureAwait(false),
						cancellationToken).ConfigureAwait(false);
				}
				catch (WorkflowScheduleRevisionConflictException)
				{
					return Changed();
				}
			})
			.WithName("ResumeSchedule")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithSummary("Resumes a paused schedule, counting its next due time from now.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_MANAGE);

	private static void MapStoredSchedulePreview(this RouteGroupBuilder group)
		=> group.MapGet("/schedules/{scheduleId}/preview", static async Task<Results<Ok<WorkflowSchedulePreviewResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string scheduleId,
				int count,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveSchedules(taskHub) is not { } schedules)
				{
					return context.LacksScheduleStore(taskHub) ? ScheduleFacetUnavailable() : TypedResults.NotFound();
				}

				if (!IsPreviewCount(count))
				{
					return PreviewCountRefused();
				}

				(bool mayUse, long? checkedRevision) = await context.CheckScheduleAsync(schedules, taskHub, scheduleId, cancellationToken).ConfigureAwait(false);
				if (!mayUse)
				{
					return TypedResults.NotFound();
				}

				try
				{
					IReadOnlyList<DateTime>? due = await schedules.PreviewScheduleAsync(scheduleId, count, checkedRevision, cancellationToken).ConfigureAwait(false);
					return due is null ? TypedResults.NotFound() : TypedResults.Ok(new WorkflowSchedulePreviewResponse { DueTimes = due });
				}
				catch (WorkflowScheduleRevisionConflictException)
				{
					return Changed();
				}
			})
			.WithName("PreviewSchedule")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithSummary("Gives the next due times of a stored schedule.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_READ);

	// Reads only, although it is a POST: the definition is too large for a query string.
	private static void MapDefinitionPreview(this RouteGroupBuilder group)
		=> group.MapPost("/schedules/preview", static Results<Ok<WorkflowSchedulePreviewResponse>, NotFound, ProblemHttpResult> (
				HttpContext context,
				string taskHub,
				PreviewWorkflowScheduleRequest request) =>
			{
				if (context.ResolveSchedules(taskHub) is not { } schedules)
				{
					return context.LacksScheduleStore(taskHub) ? ScheduleFacetUnavailable() : TypedResults.NotFound();
				}

				if (!IsPreviewCount(request.Count))
				{
					return PreviewCountRefused();
				}

				if (request.Definition is null)
				{
					return Refused("The definition must be given.");
				}

				try
				{
					return TypedResults.Ok(new WorkflowSchedulePreviewResponse { DueTimes = schedules.PreviewSchedule(request.Definition, request.Count) });
				}
				catch (ArgumentException exception)
				{
					return Refused(exception.Message);
				}
			})
			.WithName("PreviewScheduleDefinition")
			.WithNameTreatment(WorkflowNameTreatment.NoInstanceData)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Gives the next due times of a definition without storing it.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_READ);

	/// <summary>Resolves the hub's schedule client, when the hub exists and its store keeps schedules.</summary>
	private static IWorkflowScheduleClient? ResolveSchedules(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is IWorkflowScheduleStore
			? context.RequestServices.GetKeyedService<IWorkflowScheduleClient>(taskHub)
			: null;

	/// <summary>Tells a hub whose store keeps no schedules from a hub that is not there.</summary>
	private static bool LacksScheduleStore(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not (null or IWorkflowScheduleStore);

	private static ProblemHttpResult ScheduleFacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the schedule facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	/// <summary>Who the caller is, named as for an approval decision.</summary>
	private static string? Actor(this HttpContext context)
		=> context.RequestServices.GetService<IWorkflowApprovalUserResolver>()?.GetUserId(context.User);

	private static bool IsPreviewCount(int count) => count is >= 1 and <= WorkflowScheduleLimits.MAX_BACKFILL_OCCURRENCES;

	private static ProblemHttpResult PreviewCountRefused()
		=> Refused($"The count must be from 1 to {WorkflowScheduleLimits.MAX_BACKFILL_OCCURRENCES}.");

	private static ProblemHttpResult Refused(string reason)
		=> TypedResults.Problem(reason, statusCode: StatusCodes.Status400BadRequest);

	private static ProblemHttpResult Conflicting(string reason)
		=> TypedResults.Problem(reason, statusCode: StatusCodes.Status409Conflict);

	private static ProblemHttpResult Changed()
		=> Conflicting("The schedule was changed in the meantime; read it again.");
}
