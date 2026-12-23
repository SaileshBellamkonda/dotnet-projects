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

/// <content>The child workflows of one execution.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>The history events read to find the record that starts an execution, which stands at its beginning.</summary>
	private const int START_EVENTS = 50;

	/// <summary>Maps the direct child workflows of one execution.</summary>
	/// <remarks>
	/// It lists instances and reads the parent, so a caller needs both policies. A rewound or run-again execution carries
	/// calls over from the earlier ones, whose children keep naming the execution that started them: those are listed too,
	/// as far as the history of this execution still asks for them.
	/// </remarks>
	private static void MapWorkflowChildren(this RouteGroupBuilder group)
		=> group.MapGet("/workflows/{instanceId}/children", static async Task<Results<Ok<WorkflowPageResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				string? executionId,
				int? pageSize,
				string? continuationToken,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveState(taskHub) is not { } store || context.ResolveInsights(taskHub) is not { } insights)
				{
					return context.HubExists(taskHub)
						? InsightsFacetUnavailable()
						: TypedResults.NotFound();
				}

				WorkflowSnapshot? parent = await store.GetWorkflowStateAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
				IReadOnlyList<string>? patterns = await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);

				// A parent the caller may not see reads as no parent at all, before anything of its children is read.
				if (parent is null
					|| (patterns is not null && !WorkflowNamePatterns.IsExecutionAllowed(patterns, parent.Name, parent.Instance.InstanceId)))
				{
					return TypedResults.NotFound();
				}

				if (parent.Instance.ExecutionId is not { } current)
				{
					return TypedResults.Ok(new WorkflowPageResponse { Instances = [] });
				}

				IReadOnlyList<string> earlier = await ReadEarlierExecutionIdsAsync(insights, instanceId, current, cancellationToken).ConfigureAwait(false);

				WorkflowQueryResult page;
				try
				{
					page = await insights
						.QueryChildWorkflowsAsync(instanceId, [current, .. earlier], ClampPageSize(pageSize), continuationToken, cancellationToken)
						.ConfigureAwait(false);
				}
				catch (ContinuationTokenMismatchException exception)
				{
					return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
				}

				IEnumerable<WorkflowSnapshot> children = page.Instances;
				if (page.Instances.Any(child => !StartedBy(child, current)))
				{
					IReadOnlyList<WorkflowHistoryEnvelope> history = await store.GetHistoryEventsAsync(instanceId, current, cancellationToken).ConfigureAwait(false);
					HashSet<string> asked = ReadSubWorkflowInstanceIds(history);
					children = page.Instances.Where(child => StartedBy(child, current) || asked.Contains(child.Instance.InstanceId));
				}

				// The page may come back short or empty with a token still set: the rows are cut, never refilled, so the
				// response holds nothing that counts what was cut.
				if (patterns is not null)
				{
					children = children.Where(child => WorkflowNamePatterns.IsExecutionAllowed(patterns, child.Name, child.Instance.InstanceId));
				}

				return TypedResults.Ok(new WorkflowPageResponse
				{
					Instances = [.. children.Select(WorkflowInstanceResponse.ListRow)],
					ContinuationToken = page.ContinuationToken,
				});
			})
			.WithName("ListChildWorkflows")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Lists the direct child workflows of one execution, the current one by default.")
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_LIST, WorkflowApiPolicies.WORKFLOWS_READ);

	private static bool StartedBy(WorkflowSnapshot child, string executionId)
		=> string.Equals(child.Parent?.Instance.ExecutionId, executionId, StringComparison.Ordinal);

	/// <summary>Reads the ids of the executions an execution was rewound or run again from.</summary>
	/// <returns>The ids, empty for an execution that was neither.</returns>
	private static async Task<IReadOnlyList<string>> ReadEarlierExecutionIdsAsync(
		IWorkflowInsightsStore insights,
		string instanceId,
		string executionId,
		CancellationToken cancellationToken)
	{
		IReadOnlyList<WorkflowHistoryEnvelope> beginning = await insights
			.GetHistoryPageAsync(instanceId, executionId, afterSequence: null, START_EVENTS, cancellationToken)
			.ConfigureAwait(false);

		WorkflowHistoryEnvelope? started = beginning.FirstOrDefault(static envelope => string.Equals(Describe(envelope).EventType, nameof(WorkflowEventType.ExecutionStarted), StringComparison.Ordinal));

		return started is not null && JsonPayloadSerializer.Default.Deserialize(started.Payload, typeof(ExecutionStartedRecord)) is ExecutionStartedRecord execution
			? [.. (execution.RewoundFromExecutionIds ?? []).Concat(execution.RerunFromExecutionIds ?? []).Distinct(StringComparer.Ordinal)]
			: [];
	}

	/// <summary>Reads the instance ids of the child workflows a history asks for.</summary>
	private static HashSet<string> ReadSubWorkflowInstanceIds(IReadOnlyList<WorkflowHistoryEnvelope> history)
	{
		HashSet<string> instanceIds = new(StringComparer.Ordinal);
		foreach (WorkflowHistoryEnvelope envelope in history)
		{
			if (string.Equals(Describe(envelope).EventType, nameof(WorkflowEventType.SubWorkflowCreated), StringComparison.Ordinal)
				&& JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(SubWorkflowCreatedRecord)) is SubWorkflowCreatedRecord { InstanceId: { } childId })
			{
				instanceIds.Add(childId);
			}
		}

		return instanceIds;
	}
}
