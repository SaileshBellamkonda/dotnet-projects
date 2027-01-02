// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.Workflow.Api.Endpoints;

/// <content>
/// The workflow name rules of the schedule routes. A schedule is judged by the workflow name stored with it, and one of a
/// name the caller may not use answers as one that is not there, as an instance does.
/// </content>
internal static partial class WorkflowScheduleEndpoints
{
	/// <summary>Refuses a definition whose workflow name the caller may not start.</summary>
	/// <returns>A task completing with the refusal, or <see langword="null"/> when the caller may go on.</returns>
	private static async Task<ProblemHttpResult?> RefuseNameAsync(this HttpContext context, string taskHub, string? workflowName, CancellationToken cancellationToken)
		=> await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
			&& (workflowName is null || !WorkflowNamePatterns.IsAllowed(patterns, workflowName))
				? TypedResults.Problem("The caller may not start workflows of this name.", statusCode: StatusCodes.Status403Forbidden)
				: null;

	// The connector test workflow is started by the connector test route only.
	private static ProblemHttpResult? RefuseConnectorTest(string? workflowName)
		=> workflowName is not null && WorkflowEndpoints.IsConnectorTestName(workflowName)
			? Refused($"'{workflowName}' is reserved for connector tests and cannot be scheduled.")
			: null;

	// A schedule of that name can only come from the store plane or host code; the API starts nothing from it either.
	private static async Task<ProblemHttpResult?> RefuseStoredConnectorTestAsync(IWorkflowScheduleClient schedules, string scheduleId, CancellationToken cancellationToken)
		=> !string.IsNullOrWhiteSpace(scheduleId)
			&& await schedules.GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false) is { } stored
			&& WorkflowEndpoints.IsConnectorTestName(stored.Definition.WorkflowName)
				? Conflicting("The schedule names the connector test workflow, which only the connector test route starts.")
				: null;

	/// <summary>Says whether the caller may act on the stored schedule of an id.</summary>
	/// <returns>
	/// A task completing with whether the route may go on, and for a restricted caller the revision whose name was checked.
	/// A blank id is never acted on. An unrestricted caller's schedule is not read.
	/// </returns>
	/// <remarks>
	/// The check and the act of a route are two steps. A route therefore acts at the checked revision only, so that a name
	/// changed by another caller between them refuses the request. An unrestricted caller's route names no revision.
	/// </remarks>
	private static async Task<(bool MayUse, long? CheckedRevision)> CheckScheduleAsync(
		this HttpContext context, IWorkflowScheduleClient schedules, string taskHub, string scheduleId, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(scheduleId))
		{
			return (false, null);
		}

		if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is not { } patterns)
		{
			return (true, null);
		}

		WorkflowSchedule? stored = await schedules.GetScheduleAsync(scheduleId, cancellationToken).ConfigureAwait(false);
		return stored is not null && WorkflowNamePatterns.IsAllowed(patterns, stored.Definition.WorkflowName)
			? (true, stored.Revision)
			: (false, null);
	}

	/// <summary>Answers with a schedule, unless there is none or the caller may not use its name.</summary>
	/// <remarks>What is answered is judged too, so that a name changed after the check of a route shows nothing.</remarks>
	private static async Task<Results<Ok<WorkflowSchedule>, NotFound, ProblemHttpResult>> FoundAsync(
		this HttpContext context, string taskHub, WorkflowSchedule? schedule, CancellationToken cancellationToken)
		=> schedule is null
			|| (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
				&& !WorkflowNamePatterns.IsAllowed(patterns, schedule.Definition.WorkflowName))
				? TypedResults.NotFound()
				: TypedResults.Ok(schedule);
}
