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

internal static partial class WorkflowEndpoints
{
	private static void MapWorkflowReads(this RouteGroupBuilder group)
	{
		group.MapGet("/workflows", static async Task<Results<Ok<WorkflowPageResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string? namePrefix,
			string? instanceIdPrefix,
			WorkflowStatus[]? runtimeStatus,
			string[]? tag,
			DateTime? createdTimeFrom,
			DateTime? createdTimeTo,
			DateTime? completedTimeFrom,
			DateTime? completedTimeTo,
			bool? fetchInputsAndOutputs,
			int? pageSize,
			string? continuationToken,
			string? sort,
			bool? includeTotal,
			bool? includeEntities,
			bool? includeHidden,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
			if (!canServe)
			{
				return NameFilteringUnavailable();
			}
			if (!TryParseTagFilters(tag, out IReadOnlyDictionary<string, string>? tags, out string? malformedTag))
			{
				return TypedResults.Problem($"Malformed tag filter '{malformedTag}'; expected 'key:value'.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (!TryParseSort(sort, out bool sortDescending))
			{
				return TypedResults.Problem(
					$"Unknown sort '{sort}'; expected '{SORT_CREATED_ASCENDING}' or '{SORT_CREATED_DESCENDING}'.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			// Built once and shared, so the header can never describe a different filter than the page beneath it.
			// Entities are left out unless asked for: they share the instance table, but they are not workflows, no
			// workflow action applies to one, and they have their own /entities routes. The WorkflowQuery default stays
			// inclusive, because the engine and the store plane mean every instance.
			WorkflowQuery query = new()
			{
				NamePrefix = namePrefix,
				InstanceIdPrefix = instanceIdPrefix,
				RuntimeStatus = runtimeStatus,
				Tags = tags,
				CreatedTimeFrom = createdTimeFrom,
				CreatedTimeTo = createdTimeTo,
				CompletedTimeFrom = completedTimeFrom,
				CompletedTimeTo = completedTimeTo,
				ExcludeEntities = includeEntities != true,
				IncludeHidden = includeHidden == true,
				FetchInputsAndOutputs = fetchInputsAndOutputs ?? false,
				PageSize = ClampPageSize(pageSize),
				ContinuationToken = continuationToken,
				SortDescending = sortDescending,
				AllowedNamePatterns = allowedNamePatterns,
			};

			WorkflowQueryResult result;
			try
			{
				result = await store.QueryAsync(query, cancellationToken).ConfigureAwait(false);
			}
			catch (ContinuationTokenMismatchException exception)
			{
				// The token belongs to the other sort order: the caller's input, not a store failure.
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
			}

			// OPT-IN, because the total costs a second aggregate over the whole filtered set. This query is keyset
			// paginated precisely to avoid that cost per page, so emitting the header unconditionally would make
			// every page walk pay for a number most callers never read.
			if (includeTotal == true)
			{
				WorkflowCountResult counts = await store.CountAsync(query, cancellationToken).ConfigureAwait(false);
				context.Response.Headers["X-Total-Count"] = counts.Total.ToString(CultureInfo.InvariantCulture);
			}

			return TypedResults.Ok(new WorkflowPageResponse
			{
				Instances = [.. result.Instances.Select(WorkflowInstanceResponse.ListRow)],
				ContinuationToken = result.ContinuationToken,
			});
		})
		.WithName("ListWorkflows")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest])
		.WithSummary("Lists and searches workflow instances in a task hub.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_LIST);

		// COUNTS: an endpoint for the per-status breakdown, a HEADER for the plain total on the list above.
		//
		// The total is a scalar for a filter the caller already stated, which is exactly what X-Total-Count is for
		// and what docs/dev/code-standards.md already establishes for this repo. The breakdown is a MAP, and encoding
		// one into a header would mean inventing a format that all three GENERATED clients must hand-parse --
		// which defeats generating them. Both read the same store method, so they can never disagree.
		group.MapGet("/workflows/counts", static async Task<Results<Ok<WorkflowCountsResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string? namePrefix,
			string? instanceIdPrefix,
			WorkflowStatus[]? runtimeStatus,
			string[]? tag,
			DateTime? createdTimeFrom,
			DateTime? createdTimeTo,
			DateTime? completedTimeFrom,
			DateTime? completedTimeTo,
			bool? includeEntities,
			bool? includeHidden,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
			if (!canServe)
			{
				return NameFilteringUnavailable();
			}
			if (!TryParseTagFilters(tag, out IReadOnlyDictionary<string, string>? tags, out string? malformedTag))
			{
				return TypedResults.Problem($"Malformed tag filter '{malformedTag}'; expected 'key:value'.", statusCode: StatusCodes.Status400BadRequest);
			}

			WorkflowCountResult result = await store.CountAsync(
				new WorkflowQuery
				{
					NamePrefix = namePrefix,
					InstanceIdPrefix = instanceIdPrefix,
					RuntimeStatus = runtimeStatus,
					Tags = tags,
					CreatedTimeFrom = createdTimeFrom,
					CreatedTimeTo = createdTimeTo,
					CompletedTimeFrom = completedTimeFrom,
					CompletedTimeTo = completedTimeTo,
					ExcludeEntities = includeEntities != true,
					IncludeHidden = includeHidden == true,
					AllowedNamePatterns = allowedNamePatterns,
				},
				cancellationToken).ConfigureAwait(false);

			return TypedResults.Ok(new WorkflowCountsResponse
			{
				// Keyed by the enum NAME so the JSON is self-describing rather than a map of integers, matching how
				// the status reaches the wire everywhere else in this API.
				CountsByStatus = result.CountsByStatus.ToDictionary(entry => entry.Key.ToString(), entry => entry.Value, StringComparer.Ordinal),
				Total = result.Total,
			});
		})
		.WithName("CountWorkflows")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest])
		.WithSummary("Counts workflow instances matching a filter, grouped by run status.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_LIST);

		group.MapWorkflowTrend();
		group.MapWorkflowRuns();

		group.MapGet("/workflows/{instanceId}", static async Task<Results<Ok<WorkflowInstanceResponse>, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			WorkflowSnapshot? snapshot = await store
				.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken)
				.ConfigureAwait(false);

			// A name the caller may not see reads as no instance at all: the same 404, with nothing to tell them apart.
			if (snapshot is not null
				&& await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
				&& !WorkflowNamePatterns.IsExecutionAllowed(patterns, snapshot.Name, snapshot.Instance.InstanceId))
			{
				return TypedResults.NotFound();
			}

			return snapshot is null
				? TypedResults.NotFound()
				: TypedResults.Ok(WorkflowInstanceResponse.From(snapshot));
		})
		.WithName("GetWorkflow")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.WithSummary("Reads a workflow instance's current execution.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_READ);

		group.MapGet("/workflows/{instanceId}/executions", static async Task<Results<Ok<IReadOnlyList<WorkflowInstanceResponse>>, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			IReadOnlyList<WorkflowSnapshot> executions = await store
				.GetAllExecutionStatesAsync(instanceId, cancellationToken)
				.ConfigureAwait(false);

			if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns)
			{
				executions = [.. executions.Where(execution => WorkflowNamePatterns.IsExecutionAllowed(patterns, execution.Name, execution.Instance.InstanceId))];
			}

			return executions.Count == 0
				? TypedResults.NotFound()
				: TypedResults.Ok<IReadOnlyList<WorkflowInstanceResponse>>([.. executions.Select(WorkflowInstanceResponse.From)]);
		})
		.WithName("ListWorkflowExecutions")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.WithSummary("Lists every execution generation of a workflow instance.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_READ);

		// Route note: /{instanceId}/{executionId} would be shadowed by /{instanceId}/terminate under literal-beats-
		// parameter precedence, so the execution id sits behind a literal segment.
		group.MapGet("/workflows/{instanceId}/executions/{executionId}/history",
			static async Task<Results<Ok<IReadOnlyList<WorkflowHistoryEventResponse>>, NotFound>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				string executionId,
				long? afterSequence,
				int? pageSize,
				bool? summary,
				CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
				&& !await IsExecutionVisibleAsync(store, patterns, instanceId, executionId, cancellationToken).ConfigureAwait(false))
			{
				return TypedResults.NotFound();
			}

			// Unbounded unless a size is asked for: the whole history in one read is what this route has always answered.
			int? limit = pageSize is null ? null : ClampPageSize(pageSize);

			IReadOnlyList<WorkflowHistoryEnvelope> events = await ReadHistoryAsync(store, instanceId, executionId, afterSequence, limit, cancellationToken)
				.ConfigureAwait(false);

			// An empty history is ambiguous at the store: it means "no such execution" OR "this execution has not
			// recorded anything yet". Returning 200-with-empty for both makes a typo indistinguishable from a healthy
			// young instance, so the existence question is asked separately rather than inferred from the count.
			if (events.Count == 0
				&& await store.GetWorkflowStateAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false) is null)
			{
				return TypedResults.NotFound();
			}

			// A full page may or may not be the last one; a short one is.
			if (events.Count > 0 && events.Count == limit)
			{
				context.Response.Headers[NEXT_SEQUENCE_HEADER] = events[^1].SequenceNumber.ToString(CultureInfo.InvariantCulture);
			}

			return TypedResults.Ok<IReadOnlyList<WorkflowHistoryEventResponse>>(
				[.. events.Select(envelope => summary == true ? WorkflowHistorySummary.Abridge(Describe(envelope), envelope.Payload) : Describe(envelope))]);
		})
		.WithName("GetWorkflowHistory")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.WithSummary("Reads one execution's recorded history, whole or a page at a time, in full or as a summary.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_READ);

		// Keyed on the sequence number rather than the event id: completion events all carry the event id -1.
		group.MapGet("/workflows/{instanceId}/executions/{executionId}/history/{sequenceNumber:long}",
			static async Task<Results<Ok<WorkflowHistoryEventResponse>, NotFound>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				string executionId,
				long sequenceNumber,
				CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store || sequenceNumber < 0)
			{
				return TypedResults.NotFound();
			}

			if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
				&& !await IsExecutionVisibleAsync(store, patterns, instanceId, executionId, cancellationToken).ConfigureAwait(false))
			{
				return TypedResults.NotFound();
			}

			// A page of one starting just before it. A different first row means this sequence number does not exist.
			IReadOnlyList<WorkflowHistoryEnvelope> events = await ReadHistoryAsync(store, instanceId, executionId, sequenceNumber - 1, 1, cancellationToken)
				.ConfigureAwait(false);

			return events is [{ } found, ..] && found.SequenceNumber == sequenceNumber
				? TypedResults.Ok(Describe(found))
				: TypedResults.NotFound();
		})
		.WithName("GetWorkflowHistoryEvent")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.WithSummary("Reads one recorded history event in full.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_READ);

		group.MapWorkflowChildren();
		group.MapWorkflowPending();
		group.MapWorkflowPendingSteps();
		group.MapWorkflowLogs();
		group.MapWorkflowEvents();
	}

	private static void MapWorkflowTrend(this RouteGroupBuilder group)
		=> group.MapGet("/workflows/counts/trend", static async Task<Results<Ok<WorkflowTrendResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				DateTimeOffset from,
				DateTimeOffset to,
				TimeSpan bucket,
				string? namePrefix,
				string[]? tag,
				bool? includeHidden,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveInsights(taskHub) is not { } insights)
				{
					return context.HubExists(taskHub)
						? InsightsFacetUnavailable()
						: TypedResults.NotFound();
				}

				(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
				if (!canServe)
				{
					return NameFilteringUnavailable();
				}
				if (!TryParseTagFilters(tag, out IReadOnlyDictionary<string, string>? tags, out string? malformedTag))
				{
					return TypedResults.Problem($"Malformed tag filter '{malformedTag}'; expected 'key:value'.", statusCode: StatusCodes.Status400BadRequest);
				}

				if (bucket < TimeSpan.FromSeconds(1) || bucket.Ticks % TimeSpan.TicksPerSecond != 0)
				{
					return TypedResults.Problem("The bucket must be a whole number of seconds, at least one.", statusCode: StatusCodes.Status400BadRequest);
				}

				DateTime start = ToStorePrecision(from);
				DateTime end = ToStorePrecision(to);
				if (end <= start)
				{
					return TypedResults.Problem("'to' must be later than 'from'.", statusCode: StatusCodes.Status400BadRequest);
				}

				long span = (end - start).Ticks;
				long bucketCount = (span / bucket.Ticks) + (span % bucket.Ticks == 0 ? 0 : 1);
				if (bucketCount > MAX_TREND_BUCKETS)
				{
					return TypedResults.Problem(
						$"That range needs {bucketCount} buckets; at most {MAX_TREND_BUCKETS} are returned. Widen the bucket or narrow the range.",
						statusCode: StatusCodes.Status400BadRequest);
				}

				IReadOnlyList<WorkflowTrendBucket> counted = await insights.GetTrendAsync(
					new WorkflowTrendQuery { TimeFrom = start, TimeTo = end, Bucket = bucket, NamePrefix = namePrefix, Tags = tags, IncludeHidden = includeHidden == true, AllowedNamePatterns = allowedNamePatterns },
					cancellationToken).ConfigureAwait(false);

				return TypedResults.Ok(DescribeTrend(counted, start, bucket, bucketCount));
			})
			.WithName("GetWorkflowTrend")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Counts the workflows created and completed in each interval of a time range.")
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_LIST);
}
