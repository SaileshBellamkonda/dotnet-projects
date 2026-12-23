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

/// <content>The recent runs of one workflow, with where each of their steps stands.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>The runs returned when a caller does not say how many.</summary>
	private const int DEFAULT_RUN_COUNT = 25;

	/// <summary>The most runs one request returns.</summary>
	private const int MAX_RUN_COUNT = 100;

	/// <summary>The most history events read of one run, so that a request reads a bounded amount.</summary>
	private const int MAX_RUN_EVENTS = MAX_PAGE_SIZE;

	/// <summary>A step that was asked for and has no answer.</summary>
	private const string STEP_SCHEDULED = "Scheduled";

	/// <summary>A step that returned.</summary>
	private const string STEP_COMPLETED = "Completed";

	/// <summary>A step that failed.</summary>
	private const string STEP_FAILED = "Failed";

	/// <summary>Maps the recent runs of one workflow.</summary>
	/// <remarks>
	/// Beside <c>/workflows</c> rather than below it, where it would take the place of an instance of that id. It lists
	/// instances and reads their histories, so a caller needs both policies. Histories are read one at a time, so no more
	/// than one is held at once.
	/// </remarks>
	private static void MapWorkflowRuns(this RouteGroupBuilder group)
		=> group.MapGet("/runs", static async Task<Results<Ok<WorkflowRunsResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string name,
				int? limit,
				bool? includeHidden,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveInsights(taskHub) is not { } insights)
				{
					return context.HubExists(taskHub)
						? InsightsFacetUnavailable()
						: TypedResults.NotFound();
				}

				if (string.IsNullOrWhiteSpace(name))
				{
					return TypedResults.Problem("A workflow name is required.", statusCode: StatusCodes.Status400BadRequest);
				}

				// A name the caller may not see has no runs for them, which is what a name with none answers, and the store is
				// not read. The limit and the hidden flag only narrow what the store returns under that name.
				IReadOnlyList<string>? patterns = await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
				if (patterns is not null && !WorkflowNamePatterns.IsAllowed(patterns, name))
				{
					return TypedResults.Ok(new WorkflowRunsResponse { Name = name, Runs = [] });
				}

				IReadOnlyList<WorkflowSnapshot> runs = await insights
					.GetRecentRunsAsync(name, limit is > 0 ? Math.Min(limit.Value, MAX_RUN_COUNT) : DEFAULT_RUN_COUNT, includeHidden == true, cancellationToken)
					.ConfigureAwait(false);

				List<WorkflowRunResponse> described = new(runs.Count);
				foreach (WorkflowSnapshot run in runs.Where(run => patterns is null || WorkflowNamePatterns.IsExecutionAllowed(patterns, run.Name, run.Instance.InstanceId)))
				{
					described.Add(await DescribeRunAsync(insights, run, cancellationToken).ConfigureAwait(false));
				}

				return TypedResults.Ok(new WorkflowRunsResponse { Name = name, Runs = described });
			})
			.WithName("ListWorkflowRuns")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Lists the recent runs of one workflow with where each of their steps stands.")
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_LIST, WorkflowApiPolicies.WORKFLOWS_READ);

	/// <summary>Describes one run from the start of its history.</summary>
	private static async Task<WorkflowRunResponse> DescribeRunAsync(IWorkflowInsightsStore insights, WorkflowSnapshot run, CancellationToken cancellationToken)
	{
		// One event more than is described, which tells a history that ends there from one that goes on.
		IReadOnlyList<WorkflowHistoryEnvelope> history = run.Instance.ExecutionId is { } executionId
			? await insights.GetHistoryPageAsync(run.Instance.InstanceId, executionId, afterSequence: null, MAX_RUN_EVENTS + 1, cancellationToken).ConfigureAwait(false)
			: [];

		return new WorkflowRunResponse
		{
			InstanceId = run.Instance.InstanceId,
			ExecutionId = run.Instance.ExecutionId,
			Version = run.Version,
			Status = run.Status,
			CreatedTime = run.CreatedTime,
			CompletedTime = run.CompletedTime,
			Steps = DescribeRunSteps(history.Take(MAX_RUN_EVENTS)),
			IsTruncated = history.Count > MAX_RUN_EVENTS,
		};
	}

	/// <summary>Reads each step name a history asked for, in the order first asked for, and how its latest call stands.</summary>
	private static List<WorkflowRunStepResponse> DescribeRunSteps(IEnumerable<WorkflowHistoryEnvelope> history)
	{
		List<string> names = [];
		Dictionary<string, int> latestCalls = new(StringComparer.Ordinal);
		Dictionary<int, string> answers = [];

		foreach (WorkflowHistoryEnvelope envelope in history)
		{
			switch (ReadStepEvent(envelope))
			{
				case StepScheduledRecord scheduled:
					if (!latestCalls.ContainsKey(scheduled.Name))
					{
						names.Add(scheduled.Name);
					}

					latestCalls[scheduled.Name] = scheduled.EventId;
					break;

				case StepCompletedRecord completed:
					answers[completed.TaskScheduledId] = STEP_COMPLETED;
					break;

				case StepFailedRecord failed:
					answers[failed.TaskScheduledId] = STEP_FAILED;
					break;
			}
		}

		return [.. names.Select(name => new WorkflowRunStepResponse { Name = name, State = answers.GetValueOrDefault(latestCalls[name], STEP_SCHEDULED) })];
	}

	/// <summary>Reads a history entry that records a step.</summary>
	/// <returns>The step record, or <see langword="null"/> for any other entry.</returns>
	private static WorkflowEvent? ReadStepEvent(WorkflowHistoryEnvelope envelope)
	{
		Type? recordType = Describe(envelope).EventType switch
		{
			nameof(WorkflowEventType.StepScheduled) => typeof(StepScheduledRecord),
			nameof(WorkflowEventType.StepCompleted) => typeof(StepCompletedRecord),
			nameof(WorkflowEventType.StepFailed) => typeof(StepFailedRecord),
			_ => null,
		};

		return recordType is null
			? null
			: (WorkflowEvent?)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, recordType);
	}
}
