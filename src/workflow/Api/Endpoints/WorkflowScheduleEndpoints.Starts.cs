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

/// <content>The routes that start instances of a schedule by hand: trigger and backfill.</content>
internal static partial class WorkflowScheduleEndpoints
{
	private static void MapScheduleTrigger(this RouteGroupBuilder group)
		=> group.MapPost("/schedules/{scheduleId}/trigger", static async Task<Results<Ok<WorkflowScheduleStartResult>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string scheduleId,
				TriggerWorkflowScheduleRequest? request,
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

				WorkflowScheduleStartResult? started;
				try
				{
					started = await schedules.TriggerScheduleAsync(scheduleId, request?.RequestId, checkedRevision, cancellationToken).ConfigureAwait(false);
				}
				catch (ArgumentException exception)
				{
					return Refused(exception.Message);
				}
				catch (WorkflowScheduleRevisionConflictException)
				{
					return Changed();
				}

				if (started is null)
				{
					return TypedResults.NotFound();
				}

				return started.Status == WorkflowScheduleStartStatus.TakenByAnother
					? Conflicting($"Instance {started.InstanceId} is held by an instance that is not of this schedule, so nothing was started.")
					: TypedResults.Ok(started);
			})
			.WithName("TriggerSchedule")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithSummary("Starts an instance of a schedule now. A repeat with the same request id starts nothing while the instance exists.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_MANAGE);

	private static void MapScheduleBackfill(this RouteGroupBuilder group)
		=> group.MapPost("/schedules/{scheduleId}/backfill", static async Task<Results<Ok<WorkflowScheduleBackfillResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string scheduleId,
				BackfillWorkflowScheduleRequest request,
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

				IReadOnlyList<WorkflowScheduleStartResult>? starts;
				try
				{
					starts = await schedules.BackfillScheduleAsync(scheduleId, request.From, request.To, checkedRevision, cancellationToken).ConfigureAwait(false);
				}
				catch (ArgumentException exception)
				{
					return Refused(exception.Message);
				}
				catch (WorkflowScheduleRevisionConflictException)
				{
					return Changed();
				}

				if (starts is null)
				{
					return TypedResults.NotFound();
				}

				WorkflowScheduleStartResult[] taken = [.. starts.Where(static start => start.Status == WorkflowScheduleStartStatus.TakenByAnother)];
				return taken.Length > 0
					? Conflicting(
						$"Nothing was started for {taken.Length} of the {starts.Count} due times, whose instance ids are held by instances that are not of this schedule, " +
						$"the first {taken[0].InstanceId}. The other due times have their instances.")
					: TypedResults.Ok(new WorkflowScheduleBackfillResponse { Starts = starts });
			})
			.WithName("BackfillSchedule")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithSummary("Starts the due times of a past range, at most 100 of them.")
			.RequireAuthorization(WorkflowApiPolicies.SCHEDULES_MANAGE);
}
