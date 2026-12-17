// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

internal static partial class WorkflowStoreEndpoints
{
	/// <summary>Maps the <see cref="Store.IWorkflowStateStore"/> read members, newly exposed on this plane with SPI-native fidelity.</summary>
	/// <remarks>
	/// The control plane's read routes (<see cref="WorkflowEndpoints"/>) exist for a human/dashboard caller and
	/// deliberately narrow what they return; these exist so a remote <c>IWorkflowStore</c> has no fidelity gap
	/// versus a local one, and therefore return the SPI's own model types unabridged.
	/// </remarks>
	private static void MapStateEndpoints(this RouteGroupBuilder group)
	{
		group.MapGet("/store/state/{instanceId}", static async Task<Results<Ok<WorkflowSnapshot>, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			string? executionId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			WorkflowSnapshot? snapshot = await store.GetWorkflowStateAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
			return snapshot is null ? TypedResults.NotFound() : TypedResults.Ok(snapshot);
		})
		.WithName("GetWorkflowState")
		.WithSummary("Reads one execution's current state.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapGet("/store/state/{instanceId}/executions", static async Task<Results<Ok<IReadOnlyList<WorkflowSnapshot>>, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			IReadOnlyList<WorkflowSnapshot> executions = await store.GetAllExecutionStatesAsync(instanceId, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(executions);
		})
		.WithName("GetAllExecutionStates")
		.WithSummary("Reads the state of every execution an instance has had.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapGet("/store/state/{instanceId}/executions/{executionId}/history", static async Task<Results<Ok<IReadOnlyList<WorkflowHistoryEnvelope>>, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			string executionId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			IReadOnlyList<WorkflowHistoryEnvelope> events = await store.GetHistoryEventsAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(events);
		})
		.WithName("GetHistoryEvents")
		.WithSummary("Reads one execution's history, in order.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapGet("/store/state/{instanceId}/steps", static async Task<Results<Ok<IReadOnlyList<WorkflowStepQueueEntry>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// A store that is itself a proxy says null when the one behind it cannot read its queue.
			IReadOnlyList<WorkflowStepQueueEntry>? entries = store is IWorkflowStepQueueStore stepQueue
				? await stepQueue.GetStepQueueAsync(instanceId, cancellationToken).ConfigureAwait(false)
				: null;

			return entries is null ? StepQueueFacetUnavailable() : TypedResults.Ok(entries);
		})
		.WithName("GetStepQueue")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Reads the step messages queued for an instance, and which a worker is running.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/query", static async Task<Results<Ok<WorkflowQueryResult>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowQuery query,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			try
			{
				WorkflowQueryResult result = await store
					.QueryAsync(query with { PageSize = WorkflowEndpoints.ClampPageSize(query.PageSize) }, cancellationToken)
					.ConfigureAwait(false);
				return TypedResults.Ok(result);
			}
			catch (ContinuationTokenMismatchException exception)
			{
				return TypedResults.Problem(
					exception.Message,
					statusCode: StatusCodes.Status400BadRequest,
					type: CONTINUATION_TOKEN_MISMATCH_PROBLEM_TYPE);
			}
		})
		.WithName("QueryWorkflows")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest])
		.WithSummary("Queries instances with full predicate fidelity.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/query/counts", static async Task<Results<Ok<WorkflowCountResult>, NotFound>> (
			HttpContext context,
			string taskHub,
			WorkflowQuery query,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			WorkflowCountResult result = await store.CountAsync(query, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(result);
		})
		.WithName("CountWorkflowsOnStorePlane")
		.WithSummary("Counts the workflows matching a filter, grouped by run status, with full predicate fidelity.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/purge", static async Task<Results<Ok<WorkflowPurgeResult>, NotFound>> (
			HttpContext context,
			string taskHub,
			WorkflowPurgeFilter filter,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			WorkflowPurgeResult result = await store
				.PurgeInstancesAsync(
					filter with { Limit = Math.Clamp(filter.Limit ?? WorkflowEndpoints.MAX_PAGE_SIZE, 0, WorkflowEndpoints.MAX_PAGE_SIZE) },
					cancellationToken)
				.ConfigureAwait(false);
			return TypedResults.Ok(result);
		})
		.WithName("PurgeWorkflowsOnStorePlane")
		.WithSummary("Permanently deletes the instances a filter selects, with full predicate fidelity.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static void MapLogEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/logs", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowLogAppendRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowLogStore logs)
			{
				return LogFacetUnavailable();
			}

			if (string.IsNullOrWhiteSpace(request.InstanceId)
				|| string.IsNullOrWhiteSpace(request.ExecutionId)
				|| request.Entries is null
				|| request.Entries.Any(static entry => entry is null)
				|| request.MaxEntryBytes <= 0
				|| request.MaxEntriesPerExecution <= 0)
			{
				return TypedResults.Problem(
					"An append needs an instance id, an execution id, entries, and limits greater than zero.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			// The server's caps, not the caller's: asking for less is honored, asking for more is cut to them.
			WorkflowLogAppendRequest capped = request with
			{
				MaxEntryBytes = Math.Min(request.MaxEntryBytes, WorkflowLogLimits.DEFAULT_MAX_ENTRY_BYTES),
				MaxEntriesPerExecution = Math.Min(request.MaxEntriesPerExecution, WorkflowLogLimits.DEFAULT_MAX_ENTRIES_PER_EXECUTION),
			};

			await logs.AppendLogsAsync(capped, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("AppendLogs")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Appends entries to one execution's log, up to the execution's entry limit.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/logs/query", static async Task<Results<Ok<IReadOnlyList<WorkflowLogEntry>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowLogQuery query,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (string.IsNullOrWhiteSpace(query.InstanceId) || string.IsNullOrWhiteSpace(query.ExecutionId))
			{
				return TypedResults.Problem("A log read needs an instance id and an execution id.", statusCode: StatusCodes.Status400BadRequest);
			}

			// A store that is itself a proxy says null when the one behind it keeps no logs.
			IReadOnlyList<WorkflowLogEntry>? entries = store is IWorkflowLogStore logs
				? await logs.GetLogsAsync(query with { PageSize = WorkflowEndpoints.ClampPageSize(query.PageSize) }, cancellationToken).ConfigureAwait(false)
				: null;

			return entries is null ? LogFacetUnavailable() : TypedResults.Ok(entries);
		})
		.WithName("GetLogsOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Reads part of one execution's log, oldest first.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}
}
