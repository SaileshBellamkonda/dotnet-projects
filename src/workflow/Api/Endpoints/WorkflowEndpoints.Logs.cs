// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <content>What an execution's workflow and steps logged.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>Maps the log read: one execution's entries after a cursor, narrowed by step and severity.</summary>
	/// <remarks>
	/// Every page with entries carries <c>X-Next-Sequence</c>, the sequence number of its last one, and not only a full
	/// page as history does: a store may return fewer entries than asked for. A page without entries carries none.
	/// </remarks>
	private static void MapWorkflowLogs(this RouteGroupBuilder group)
		=> group.MapGet("/workflows/{instanceId}/executions/{executionId}/logs",
			static async Task<Results<Ok<IReadOnlyList<WorkflowLogEntryResponse>>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				string executionId,
				long? afterSequence,
				int? taskId,
				string? level,
				int? pageSize,
				CancellationToken cancellationToken) =>
			{
				if (context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not { } store)
				{
					return TypedResults.NotFound();
				}

				// Before anything is read or validated, so a hidden execution answers as a missing one. A store that cannot
				// say whether the execution exists cannot enforce the names, so a restricted caller is refused.
				if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns)
				{
					if (store is not IWorkflowStateStore stateStore)
					{
						return NameFilteringUnavailable();
					}

					if (!await IsExecutionVisibleAsync(stateStore, patterns, instanceId, executionId, cancellationToken).ConfigureAwait(false))
					{
						return TypedResults.NotFound();
					}
				}

				if (!TryParseLogLevel(level, out WorkflowLogLevel minimumLevel))
				{
					return TypedResults.Problem(
						$"'{level}' is not a log level. Use one of {string.Join(", ", Enum.GetNames<WorkflowLogLevel>())}.",
						statusCode: StatusCodes.Status400BadRequest);
				}

				int limit = ClampPageSize(pageSize);

				// A store that is itself a proxy says null when the one behind it keeps no logs.
				IReadOnlyList<WorkflowLogEntry>? entries = store is IWorkflowLogStore logs
					? await logs.GetLogsAsync(
						new WorkflowLogQuery
						{
							InstanceId = instanceId,
							ExecutionId = executionId,
							AfterSequence = afterSequence,
							TaskId = taskId,
							MinimumLevel = minimumLevel,
							PageSize = limit,
						},
						cancellationToken).ConfigureAwait(false)
					: null;

				if (entries is null)
				{
					return TypedResults.Problem(
						"The configured store for this task hub does not implement the log facet.",
						statusCode: StatusCodes.Status501NotImplemented);
				}

				// As for history: an empty read is also what an execution that does not exist gives, so that is asked apart.
				if (entries.Count == 0
					&& await store.GetWorkflowStateAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false) is null)
				{
					return TypedResults.NotFound();
				}

				if (entries.Count > 0)
				{
					context.Response.Headers[NEXT_SEQUENCE_HEADER] = entries[^1].SequenceNumber.ToString(CultureInfo.InvariantCulture);
				}

				return TypedResults.Ok<IReadOnlyList<WorkflowLogEntryResponse>>([.. entries.Select(WorkflowLogEntryResponse.From)]);
			})
			.WithName("GetWorkflowLogs")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Reads what one execution's workflow and steps logged, oldest first, a page at a time.")
			.RequireAuthorization(WorkflowApiPolicies.LOGS_READ);

	/// <summary>Reads the least severe level asked for; every level when none is.</summary>
	/// <returns><see langword="false"/> for a value that names no level.</returns>
	private static bool TryParseLogLevel(string? level, out WorkflowLogLevel minimumLevel)
	{
		minimumLevel = WorkflowLogLevel.Trace;
		return string.IsNullOrWhiteSpace(level) || (Enum.TryParse(level, ignoreCase: true, out minimumLevel) && Enum.IsDefined(minimumLevel));
	}
}
