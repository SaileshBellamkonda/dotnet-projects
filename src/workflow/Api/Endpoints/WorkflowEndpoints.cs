// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Maps the workflow and entity endpoints onto a task-hub-scoped route group.
/// </summary>
/// <remarks>
/// <strong>Every handler is written around <c>TypedResults</c> and DTOs rather than raw <c>HttpContext</c>.</strong>
/// That is not style: a hand-rolled <c>async context =&gt; …</c> handler produces an OpenAPI operation with no
/// response schema at all, and nothing fails — the API serves requests correctly and the document is served too,
/// just empty. Three clients are generated from that document, so an empty schema is an empty client.
/// </remarks>
internal static partial class WorkflowEndpoints
{
	/// <summary>The page size used when a caller does not ask for one.</summary>
	/// <remarks>Shared (internal, not private) so <see cref="WorkflowStoreEndpoints"/> clamps store-plane paging/limits by the same bounds.</remarks>
	internal const int DEFAULT_PAGE_SIZE = 100;

	/// <summary>The largest page this API will ask a store for, however large a page the caller requested.</summary>
	/// <remarks>Shared (internal, not private) so <see cref="WorkflowStoreEndpoints"/> clamps store-plane paging/limits by the same bounds.</remarks>
	internal const int MAX_PAGE_SIZE = 1000;

	/// <summary>The most intervals one trend request may ask for.</summary>
	private const int MAX_TREND_BUCKETS = 500;

	/// <summary>The header naming the <c>afterSequence</c> that continues a full history page.</summary>
	private const string NEXT_SEQUENCE_HEADER = "X-Next-Sequence";

	/// <summary>The <c>sort</c> value for oldest first, which is also what omitting it means.</summary>
	private const string SORT_CREATED_ASCENDING = "createdAsc";

	/// <summary>The <c>sort</c> value for newest first.</summary>
	private const string SORT_CREATED_DESCENDING = "createdDesc";

	/// <summary>The statuses a single-instance purge will act on.</summary>
	/// <remarks>Purging a non-terminal instance destroys the history its next turn would replay from.</remarks>
	private static readonly WorkflowStatus[] _terminalStatuses =
	[
		WorkflowStatus.Completed,
		WorkflowStatus.Failed,
		WorkflowStatus.Canceled,
		WorkflowStatus.Terminated,
	];

	/// <summary>Maps every endpoint under the task-hub group.</summary>
	/// <param name="group">The <c>{taskHub}</c>-scoped route group.</param>
	/// <returns>The group, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
	public static RouteGroupBuilder MapWorkflowEndpoints(this RouteGroupBuilder group)
	{
		ArgumentNullException.ThrowIfNull(group);

		group.MapWorkflowReads();
		group.MapWorkflowControl();
		group.MapEntityReads();
		group.MapEntityControl();
		group.MapRegistryReads();

		return group;
	}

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
			// Entities are left out unless asked for: they share the instance table, but they are not workflows -- no
			// workflow action applies to one -- and they have their own /entities routes. The WorkflowQuery default stays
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

			return snapshot is null
				? TypedResults.NotFound()
				: TypedResults.Ok(WorkflowInstanceResponse.From(snapshot));
		})
		.WithName("GetWorkflow")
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

			return executions.Count == 0
				? TypedResults.NotFound()
				: TypedResults.Ok<IReadOnlyList<WorkflowInstanceResponse>>([.. executions.Select(WorkflowInstanceResponse.From)]);
		})
		.WithName("ListWorkflowExecutions")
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

			// A page of one starting just before it. A different first row means this sequence number does not exist.
			IReadOnlyList<WorkflowHistoryEnvelope> events = await ReadHistoryAsync(store, instanceId, executionId, sequenceNumber - 1, 1, cancellationToken)
				.ConfigureAwait(false);

			return events is [{ } found, ..] && found.SequenceNumber == sequenceNumber
				? TypedResults.Ok(Describe(found))
				: TypedResults.NotFound();
		})
		.WithName("GetWorkflowHistoryEvent")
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
					new WorkflowTrendQuery { TimeFrom = start, TimeTo = end, Bucket = bucket, NamePrefix = namePrefix, Tags = tags, IncludeHidden = includeHidden == true },
					cancellationToken).ConfigureAwait(false);

				return TypedResults.Ok(DescribeTrend(counted, start, bucket, bucketCount));
			})
			.WithName("GetWorkflowTrend")
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Counts the workflows created and completed in each interval of a time range.")
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_LIST);

	private static void MapWorkflowControl(this RouteGroupBuilder group)
	{
		group.MapPost("/workflows", static async Task<Results<Created<StartWorkflowResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			StartWorkflowRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client)
			{
				return TypedResults.NotFound();
			}

			if (string.IsNullOrWhiteSpace(request?.Name))
			{
				return TypedResults.Problem("A workflow name is required.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (IsEntityCallName(request.Name))
			{
				return TypedResults.Problem(
					$"'{request.Name}' is reserved for entity calls; call the entity instead.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			if (request.ReuseIfStatus is not null && string.IsNullOrWhiteSpace(request.InstanceId))
			{
				return TypedResults.Problem("ReuseIfStatus requires an explicit InstanceId.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (!string.IsNullOrWhiteSpace(request.InstanceId) && RefuseInstanceId(nameof(request.InstanceId), request.InstanceId) is { } refusal)
			{
				return refusal;
			}

			// Wrapped, not handed over as a bare string. The client serializes whatever object it is given, so a
			// string of JSON would be re-encoded into a JSON string literal and the workflow would receive quoted,
			// escaped text instead of its input.
			PreSerializedPayload input = new(PayloadPassthrough.ToStoredText(request.Input));

			// Generated here rather than through the client's own generate-id overload, so every path -- with or
			// without tags/a deferred start/reuse/hiding -- goes through the one overload that accepts StartWorkflowOptions.
			string instanceId = string.IsNullOrWhiteSpace(request.InstanceId) ? Guid.NewGuid().ToString("N") : request.InstanceId;
			StartWorkflowOptions? options = request.Tags is not null || request.StartAt is not null || request.ReuseIfStatus is not null || request.IsHidden
				? new StartWorkflowOptions { Tags = request.Tags, StartAt = request.StartAt, ReuseIfStatus = request.ReuseIfStatus, IsHidden = request.IsHidden }
				: null;

			WorkflowInstanceId started;
			try
			{
				started = await client.StartWorkflowAsync(instanceId, request.Name, request.Version, input, options, cancellationToken).ConfigureAwait(false);
			}
			catch (WorkflowInstanceAlreadyExistsException)
			{
				// A caller-chosen id that is already taken is the caller's problem to see, not a 500. Retrying a
				// create is an ordinary client behaviour, so this has to read as a conflict rather than an outage.
				return TypedResults.Problem(
					$"A workflow instance with id '{request.InstanceId}' already exists.",
					statusCode: StatusCodes.Status409Conflict);
			}
			catch (ArgumentException exception)
			{
				// StartWorkflowOptions validation (tag shape, a non-terminal ReuseIfStatus) throws ArgumentException
				// from the client, before anything reached the store.
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
			}

			return TypedResults.Created(
				InstanceRouteFor(context, taskHub, started.InstanceId),
				new StartWorkflowResponse { InstanceId = started.InstanceId, ExecutionId = started.ExecutionId });
		})
		.WithName("StartWorkflow")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict])
		.WithSummary("Starts a workflow instance.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CREATE);

		group.MapPost("/workflows/{instanceId}/terminate", static async Task<Results<Accepted, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			ControlRequest? request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client || StoreCannotHold(instanceId))
			{
				return TypedResults.NotFound();
			}

			await client.TerminateAsync(instanceId, request?.Reason ?? string.Empty, cancellationToken).ConfigureAwait(false);

			// Accepted, not Ok: termination is a queued message, not a synchronous state change. Reporting 200
			// would tell a caller the instance has stopped when it may still be mid-turn.
			return TypedResults.Accepted(new Uri(InstanceRouteFor(context, taskHub, instanceId), UriKind.Relative));
		})
		.WithName("TerminateWorkflow")
		.WithSummary("Requests termination of a workflow instance.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CONTROL);

		group.MapPost("/workflows/{instanceId}/rewind", static async Task<Results<Accepted, NotFound>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			ControlRequest? request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client || StoreCannotHold(instanceId))
			{
				return TypedResults.NotFound();
			}

			await client.RewindAsync(instanceId, request?.Reason ?? string.Empty, cancellationToken).ConfigureAwait(false);
			return TypedResults.Accepted(new Uri(InstanceRouteFor(context, taskHub, instanceId), UriKind.Relative));
		})
		.WithName("RewindWorkflow")
		.WithSummary("Rewinds a failed workflow instance so it can be retried.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CONTROL);

		group.MapControl("/workflows/{instanceId}/suspend", "SuspendWorkflow", "Suspends a running workflow instance.",
			WorkflowApiPolicies.WORKFLOWS_CONTROL, static (client, id, reason, ct) => client.SuspendAsync(id, reason, ct));
		group.MapControl("/workflows/{instanceId}/resume", "ResumeWorkflow", "Resumes a suspended workflow instance.",
			WorkflowApiPolicies.WORKFLOWS_CONTROL, static (client, id, reason, ct) => client.ResumeAsync(id, reason, ct));

		group.MapPost("/workflows/{instanceId}/raiseEvent/{eventName}", static async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			string eventName,
			JsonElement? input,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveClient(taskHub) is not { } client)
			{
				return TypedResults.NotFound();
			}

			if (RefuseInstanceId(nameof(instanceId), instanceId) is { } refusal)
			{
				return refusal;
			}

			// An event raised at an entity is a signal: the client sends it with the instance row that creates the entity,
			// and it chooses the entity and the operation. That is what the signal policy guards, so this route, which
			// has only the raise-event policy, refuses it before anything is sent. The parse is the client's own, so an
			// id the client would treat as an entity is refused here whatever its name.
			if (EntityInstanceId.TryParse(instanceId, out _, out _))
			{
				return TypedResults.Problem(
					$"'{instanceId}' is a durable entity, not a workflow: an event raised at it would create it and choose its operation without the signal policy. "
					+ $"Signal it instead: POST /entities/{{entityName}}/signal/{{entityKey}}, policy {WorkflowApiPolicies.ENTITIES_SIGNAL}.",
					statusCode: StatusCodes.Status409Conflict);
			}

			// The payload goes through as text, not as a deserialized object: the client serializes whatever it is
			// given, so handing it a JsonElement would re-encode the caller's bytes on the way past.
			await client.RaiseEventAsync(instanceId, eventName, new PreSerializedPayload(PayloadPassthrough.ToStoredText(input)), cancellationToken).ConfigureAwait(false);
			return TypedResults.Accepted(new Uri(InstanceRouteFor(context, taskHub, instanceId), UriKind.Relative));
		})
		.WithName("RaiseWorkflowEvent")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict])
		.WithSummary("Raises an external event into a workflow instance.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_RAISE_EVENT);

		group.MapDelete("/workflows/{instanceId}", static async Task<Results<Ok<PurgeResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string instanceId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// Targeted by instance id, which is the only predicate that names an instance rather than describing one.
			//
			// TERMINAL STATUSES ONLY, and this is load-bearing rather than tidy. An EMPTY status list does not mean
			// "no statuses" but "no status filter", which a store without its own guard reads as every instance -- so it
			// would purge a RUNNING instance and destroy the history its next turn replays from. Naming the terminal set
			// is what makes the filter say what it means.
			//
			// UnixEpoch rather than DateTime.MinValue: Npgsql infers the wire type from DateTime.Kind, and MinValue
			// is Unspecified, so it would be sent as a plain timestamp and cast using the session time zone rather
			// than as an explicit UTC instant. Nothing is created before 1970, so this is an unbounded floor.
			WorkflowPurgeResult result = await store.PurgeInstancesAsync(
				new WorkflowPurgeFilter
				{
					InstanceIds = [instanceId],
					CreatedTimeFrom = DateTime.UnixEpoch,
					RuntimeStatus = _terminalStatuses,
				},
				cancellationToken).ConfigureAwait(false);

			if (result.DeletedInstanceCount > 0)
			{
				return TypedResults.Ok(new PurgeResponse { DeletedInstanceCount = result.DeletedInstanceCount });
			}

			// Zero now has two meanings, and telling them apart is the caller's whole question: the instance was
			// never there, or it is still running and was deliberately spared. Reporting 404 for both would read as
			// "already gone" for an instance that is very much alive.
			WorkflowSnapshot? survivor = await store
				.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken)
				.ConfigureAwait(false);

			// The status is deliberately NOT reported. This endpoint requires the purge policy, not the read policy,
			// so naming the status would let a purge-only caller read instance state through DELETE -- state it is
			// not authorized to query directly. "Not terminal" is the whole answer the caller is owed. It also
			// sidesteps a race: the re-read is not atomic with the purge, so any status named here may already be
			// stale by the time it is read.
			return survivor is null
				? TypedResults.NotFound()
				: TypedResults.Problem(
					$"Instance '{instanceId}' is not in a terminal state and was not purged. Terminate it first, or purge it once it completes.",
					statusCode: StatusCodes.Status409Conflict);
		})
		.WithName("PurgeWorkflow")
		.ProducesProblemCodes([StatusCodes.Status409Conflict])
		.WithSummary("Purges a single workflow instance and its history.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_PURGE);

		group.MapPost("/workflows/purge", static async Task<Results<Ok<PurgeResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowPurgeFilter filter,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveState(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (filter is null)
			{
				return TypedResults.Problem("A purge filter is required.", statusCode: StatusCodes.Status400BadRequest);
			}

			// Same load-bearing rule as the single-instance purge above: an empty or missing status list means "no
			// status filter" -- so a caller who forgot to set RuntimeStatus would silently purge more than they named,
			// on a store without its own guard RUNNING instances too, instead of getting an empty result. Requiring
			// every entry to be terminal closes that gap for the bulk route the same way naming the terminal set
			// closes it for the single-instance one.
			if (!IsTerminalOnly(filter.RuntimeStatus))
			{
				return TypedResults.Problem(
					"RuntimeStatus must name at least one status, and every status must be terminal " +
						$"({string.Join(", ", _terminalStatuses)}). An empty or missing list would purge running instances.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			if (filter.Limit < 0)
			{
				return TypedResults.Problem("Limit must not be negative.", statusCode: StatusCodes.Status400BadRequest);
			}

			// An empty list is a selection with nothing in it. Refused rather than answered with a count of zero, as the
			// entity cleanup route does; leaving the property out is how a caller purges by the other predicates alone.
			if (filter.InstanceIds is { Count: 0 })
			{
				return TypedResults.Problem(
					"InstanceIds must name at least one instance when supplied. Leave it out to purge by the other predicates alone.",
					statusCode: StatusCodes.Status400BadRequest);
			}

			WorkflowPurgeResult result = await store.PurgeInstancesAsync(filter, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(new PurgeResponse { DeletedInstanceCount = result.DeletedInstanceCount });
		})
		.WithName("PurgeWorkflows")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest])
		.WithSummary("Purges every workflow instance matching a filter.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_PURGE);

		group.MapBulkControl();
		group.MapWorkflowRestart();
		group.MapWorkflowRerun();
	}

	private static void MapEntityReads(this RouteGroupBuilder group)
	{
		group.MapGet("/entities", static async Task<Results<Ok<EntityPageResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string? instanceIdStartsWith,
			bool? includeState,
			int? pageSize,
			string? continuationToken,
			bool? lockedOnly,
			bool? includeTotal,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			// Refused before the page is read: a caller that asked for the total must not take its absence for zero.
			IWorkflowInsightsStore? insights = includeTotal == true ? context.ResolveInsights(taskHub) : null;
			if (includeTotal == true && insights is null)
			{
				return InsightsFacetUnavailable();
			}

			WorkflowEntityQuery query = new()
			{
				InstanceIdStartsWith = instanceIdStartsWith,
				IncludeState = includeState ?? false,
				PageSize = ClampPageSize(pageSize),
				ContinuationToken = continuationToken,
				LockedOnly = lockedOnly,
			};

			WorkflowEntityQueryResult result = await store.QueryEntitiesAsync(query, cancellationToken).ConfigureAwait(false);

			if (insights is not null)
			{
				long total = await insights.CountEntitiesAsync(query, cancellationToken).ConfigureAwait(false);
				context.Response.Headers["X-Total-Count"] = total.ToString(CultureInfo.InvariantCulture);
			}

			return TypedResults.Ok(new EntityPageResponse
			{
				Entities = [.. result.Entities.Select(EntityResponse.From)],
				ContinuationToken = result.ContinuationToken,
			});
		})
		.WithName("ListEntities")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Lists and searches durable entities in a task hub.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_READ);

		// Two segments, matching the Durable Functions convention. A caller-supplied name without the leading @ is
		// normalized server-side by Format, and the key may itself contain @ -- which is why the key is the last
		// segment and is taken verbatim.
		// CATCH-ALL on the key, not a single segment, so that a key holding a slash reaches the handler and is refused
		// with a 400 naming the key, not lost as a 404 that reads as "no such entity". A key may hold @ signs; the rest
		// of what it may hold is InstanceIdRule's.
		group.MapGet("/entities/{entityName}/{*entityKey}", static async Task<Results<Ok<EntityResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string entityName,
			string entityKey,
			bool? includeState,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			if (RefuseEntityAddress(entityName, entityKey, out string name) is { } refusal)
			{
				return refusal;
			}

			WorkflowEntityMetadata? entity = await store
				.GetEntityAsync(EntityInstanceId.Format(name, entityKey), includeState ?? true, cancellationToken)
				.ConfigureAwait(false);

			return entity is null
				? TypedResults.NotFound()
				: TypedResults.Ok(EntityResponse.From(entity));
		})
		.WithName("GetEntity")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Reads a durable entity's metadata and, optionally, its state.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_READ);

		// Route note: "backlog" sandwiched between name and key, exactly like forceReleaseLock below -
		// {*entityKey} must be the last segment in its own template, so it can't follow the key the way an
		// ordinary sub-resource route would. Unlike forceReleaseLock this shares GetEntity's own GET verb, so the
		// two templates genuinely overlap in shape - ASP.NET Core's routing precedence always prefers the more
		// specific literal segment ("backlog") over the catch-all at the same position, verified by
		// EntityBacklogTests rather than assumed.
		group.MapGet("/entities/{entityName}/backlog/{*entityKey}", static async Task<Results<Ok<IReadOnlyList<EntityBacklogMessageResponse>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string entityName,
			string entityKey,
			int? limit,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			if (RefuseEntityAddress(entityName, entityKey, out string name) is { } refusal)
			{
				return refusal;
			}

			string instanceId = EntityInstanceId.Format(name, entityKey);

			// The entity itself must exist -- a 404 for a never-existed entity, not an always-200-empty-list that
			// can't distinguish "nothing pending" from "no such entity".
			WorkflowEntityMetadata? entity = await store.GetEntityAsync(instanceId, includeState: false, cancellationToken).ConfigureAwait(false);
			if (entity is null)
			{
				return TypedResults.NotFound();
			}

			IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await store
				.ListEntityBacklogAsync(instanceId, ClampPageSize(limit), cancellationToken)
				.ConfigureAwait(false);

			return TypedResults.Ok<IReadOnlyList<EntityBacklogMessageResponse>>([.. backlog.Select(DescribeBacklogMessage)]);
		})
		.WithName("GetEntityBacklog")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Lists the raw messages queued against a durable entity.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_READ);

		group.MapPost("/entities/cleanup", static async Task<Results<Ok<EntityCleanupResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			EntityCleanupRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			if (request is null)
			{
				return TypedResults.Problem("A cleanup request is required.", statusCode: StatusCodes.Status400BadRequest);
			}

			EntityCleanupResult result = await store.ListEntitiesForCleanupAsync(request, cancellationToken).ConfigureAwait(false);

			return TypedResults.Ok(new EntityCleanupResponse
			{
				InstanceIdsWithOrphanedLocks = result.InstanceIdsWithOrphanedLocks,
				EmptyEntityInstanceIds = result.EmptyEntityInstanceIds,
			});
		})
		.WithName("ListEntitiesForCleanup")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Reports entities that are cleanup candidates. Reports only; deletes nothing.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_CLEAN);
	}

	/// <summary>Maps entity writes: the one <see cref="IWorkflowEntityStore"/> exposes, and force-release.</summary>
	/// <remarks>
	/// A separate method from <see cref="MapEntityReads"/> rather than one more endpoint inside it, mirroring the
	/// <see cref="MapWorkflowReads"/>/<see cref="MapWorkflowControl"/> split — so a reader of the "reads" method
	/// never has to notice a write hiding among the queries.
	/// </remarks>
	private static void MapEntityControl(this RouteGroupBuilder group)
	{
		group.MapPost("/entities/cleanup/apply", static async Task<Results<Ok<EntityCleanupApplyResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			EntityCleanupApplyRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			// The ids are the whole point of the request: with none, the store would be left to choose what to delete, and
			// "every entity that matches" is a choice no caller reviewed. Required at the model level too, so a body without
			// the property never reaches here; this refuses the ones that name it as null or as nothing.
			if (request?.InstanceIds is null)
			{
				return TypedResults.Problem("The ids of the entities to delete are required.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (request.InstanceIds.Count == 0)
			{
				return TypedResults.Problem("At least one id of an entity to delete is required.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (request.Limit is <= 0)
			{
				return TypedResults.Problem("Limit must be positive when supplied.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (request.InstanceIds.Any(string.IsNullOrWhiteSpace))
			{
				return TypedResults.Problem("An instance id to delete must not be empty.", statusCode: StatusCodes.Status400BadRequest);
			}

			EntityCleanupApplyResult result = await store
				.ApplyEntityCleanupAsync(request, cancellationToken)
				.ConfigureAwait(false);

			return TypedResults.Ok(new EntityCleanupApplyResponse { DeletedInstanceIds = result.DeletedInstanceIds });
		})
		.WithName("ApplyEntityCleanup")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Deletes the entities the request names that currently match an empty-entity cleanup filter. The ids are required. Unrecoverable.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_CLEAN);

		// Route note: {*entityKey} must be the last segment in its own pattern, so unlike a workflow control
		// route (`/workflows/{instanceId}/terminate`) the verb cannot follow the key — it sits between the name
		// and the key instead. A different HTTP method and an extra literal segment versus GetEntity's
		// `/entities/{entityName}/{*entityKey}` route, so there is no conflict.
		group.MapPost("/entities/{entityName}/forceReleaseLock/{*entityKey}", static async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string entityName,
			string entityKey,
			ControlRequest? request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			if (RefuseEntityAddress(entityName, entityKey, out string name) is { } refusal)
			{
				return refusal;
			}

			string instanceId = EntityInstanceId.Format(name, entityKey);
			WorkflowEntityMetadata? entity = await store.GetEntityAsync(instanceId, includeState: false, cancellationToken).ConfigureAwait(false);
			if (entity is null)
			{
				return TypedResults.NotFound();
			}

			if (entity.LockedBy is not { } lockedBy)
			{
				return TypedResults.Problem($"Entity '{instanceId}' is not currently locked.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (context.ResolveClient(taskHub) is not { } client)
			{
				return TypedResults.NotFound();
			}

			await client.ForceReleaseEntityLockAsync(instanceId, lockedBy, request?.Reason ?? string.Empty, cancellationToken).ConfigureAwait(false);
			return TypedResults.Accepted(new Uri(EntityRouteFor(context, taskHub, name, entityKey), UriKind.Relative));
		})
		.WithName("ForceReleaseEntityLock")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Force-releases a durable entity's critical section, held by an instance that will never call the ordinary release path.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_CONTROL);

		group.MapEntitySignal();
		group.MapEntityCall();
	}

	/// <summary>Maps a control operation that queues a message and reports acceptance.</summary>
	/// <remarks>202 rather than 200 throughout: every one of these is a queued message, and 200 would tell a
	/// caller the instance has acted when it may still be mid-turn.</remarks>
	private static void MapControl(
		this RouteGroupBuilder group,
		string pattern,
		string name,
		string summary,
		string policy,
		Func<IWorkflowClient, string, string, CancellationToken, Task> operation)
		=> group.MapPost(pattern, async Task<Results<Accepted, NotFound>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				ControlRequest? request,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveClient(taskHub) is not { } client || StoreCannotHold(instanceId))
				{
					return TypedResults.NotFound();
				}

				await operation(client, instanceId, request?.Reason ?? string.Empty, cancellationToken).ConfigureAwait(false);
				return TypedResults.Accepted(new Uri(InstanceRouteFor(context, taskHub, instanceId), UriKind.Relative));
			})
			.WithName(name)
			.WithSummary(summary)
			.RequireAuthorization(policy);

	private static ProblemHttpResult EntityFacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the durable-entity facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	private static ProblemHttpResult InsightsFacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the insights facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	/// <summary>Reads an execution's history, or the part of it after a sequence number.</summary>
	/// <returns>A task completing with the events asked for, in sequence order.</returns>
	/// <remarks>
	/// A whole read goes through the same store member replay uses. A partial one uses the insights facet when the
	/// store has it, and otherwise reads everything and slices it here, so paging behaves the same either way.
	/// </remarks>
	private static async Task<IReadOnlyList<WorkflowHistoryEnvelope>> ReadHistoryAsync(
		IWorkflowStateStore store,
		string instanceId,
		string executionId,
		long? afterSequence,
		int? pageSize,
		CancellationToken cancellationToken)
	{
		bool whole = afterSequence is null && pageSize is null;
		if (!whole && store is IWorkflowInsightsStore insights)
		{
			return await insights.GetHistoryPageAsync(instanceId, executionId, afterSequence, pageSize, cancellationToken).ConfigureAwait(false);
		}

		IReadOnlyList<WorkflowHistoryEnvelope> events = await store.GetHistoryEventsAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
		if (whole)
		{
			return events;
		}

		IEnumerable<WorkflowHistoryEnvelope> following = events.Where(envelope => afterSequence is not { } after || envelope.SequenceNumber > after);
		return [.. pageSize is { } size ? following.Take(size) : following];
	}

	/// <summary>Lays a store's trend out as every interval of the range, empty ones included.</summary>
	private static WorkflowTrendResponse DescribeTrend(IReadOnlyList<WorkflowTrendBucket> counted, DateTime start, TimeSpan bucket, long bucketCount)
	{
		Dictionary<DateTime, WorkflowTrendBucket> byStart = counted.ToDictionary(entry => entry.Start);
		List<WorkflowTrendBucketResponse> buckets = [];
		for (long index = 0; index < bucketCount; index++)
		{
			DateTime bucketStart = start.AddTicks(bucket.Ticks * index);
			_ = byStart.TryGetValue(bucketStart, out WorkflowTrendBucket? found);

			buckets.Add(new WorkflowTrendBucketResponse
			{
				Start = bucketStart,
				Created = found?.Created ?? 0,
				CompletedByStatus = found is null
					? new Dictionary<string, long>(StringComparer.Ordinal)
					: found.CompletedByStatus.ToDictionary(entry => entry.Key.ToString(), entry => entry.Value, StringComparer.Ordinal),
			});
		}

		return new WorkflowTrendResponse { Buckets = buckets };
	}

	/// <summary>Converts a range bound to UTC at the microsecond precision a store keeps.</summary>
	/// <remarks>Interval starts are compared exactly with the store's, which are computed from the same, equally precise, origin.</remarks>
	private static DateTime ToStorePrecision(DateTimeOffset value)
		=> new(value.UtcTicks - (value.UtcTicks % TimeSpan.TicksPerMicrosecond), DateTimeKind.Utc);

	/// <summary>Reads the typed common fields off a stored event without losing the rest of it.</summary>
	private static WorkflowHistoryEventResponse Describe(WorkflowHistoryEnvelope envelope)
	{
		JsonElement? raw = null;
		string? eventType = null;
		int? eventId = null;
		DateTime? timestamp = null;

		try
		{
			// Global step results are for the workers that replay the history, which read it through the store routes.
			JsonElement element = JsonDocument.Parse(WorkflowGlobalSteps.RemoveResults(envelope.Payload)).RootElement.Clone();
			raw = element;

			// The discriminator lookups are gated on the payload being an OBJECT. TryGetProperty throws
			// InvalidOperationException -- not JsonException -- on any other kind, so an array- or scalar-shaped
			// payload would escape the catch below and fault the whole history response over one unusual row.
			// The store treats payloads as opaque, so this endpoint cannot assume any shape at all.
			if (element.ValueKind != JsonValueKind.Object)
			{
				return new WorkflowHistoryEventResponse { SequenceNumber = envelope.SequenceNumber, Raw = raw };
			}

			if (element.TryGetProperty("eventType", out JsonElement type))
			{
				eventType = type.GetString();
			}

			if (element.TryGetProperty("eventId", out JsonElement id) && id.TryGetInt32(out int parsedId))
			{
				eventId = parsedId;
			}

			if (element.TryGetProperty("timestamp", out JsonElement stamp) && stamp.TryGetDateTime(out DateTime parsedStamp))
			{
				timestamp = parsedStamp;
			}
		}
		catch (Exception exception) when (exception is JsonException or ArgumentNullException)
		{
			// A payload that will not parse still gets a row, carrying its sequence number and nothing else. The
			// store treats the payload as opaque, so this endpoint cannot promise it is JSON -- and dropping the
			// event would silently put a hole in a history whose whole value is being complete and ordered.
		}

		return new WorkflowHistoryEventResponse
		{
			SequenceNumber = envelope.SequenceNumber,
			EventType = eventType,
			EventId = eventId,
			Timestamp = timestamp,
			Raw = raw,
		};
	}

	/// <summary>Reads the typed common fields off a queued message without losing the rest of it.</summary>
	/// <remarks><c>Describe</c>'s own reasoning, adapted for a backlog row instead of a history row.</remarks>
	private static EntityBacklogMessageResponse DescribeBacklogMessage(EntityBacklogMessageEnvelope envelope)
	{
		JsonElement? raw = null;
		string? eventType = null;

		try
		{
			JsonElement element = JsonDocument.Parse(envelope.Payload).RootElement.Clone();
			raw = element;

			if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("eventType", out JsonElement type))
			{
				eventType = type.GetString();
			}
		}
		catch (Exception exception) when (exception is JsonException or ArgumentNullException)
		{
			// A payload that will not parse still gets a row, carrying its id and timestamps and nothing else -
			// the store treats the payload as opaque, so this endpoint cannot promise it is JSON.
		}

		return new EntityBacklogMessageResponse
		{
			MessageId = envelope.MessageId,
			EventType = eventType,
			AvailableAt = envelope.AvailableAt,
			CreatedAt = envelope.CreatedAt,
			Raw = raw,
		};
	}

	/// <summary>Declares the problem responses an endpoint really returns.</summary>
	/// <param name="builder">The endpoint being described.</param>
	/// <param name="statusCodes">Every non-success code this endpoint can produce.</param>
	/// <returns>The builder, for chaining.</returns>
	/// <remarks>
	/// Needed because <c>ProblemHttpResult</c> populates its own metadata from a <em>static</em> member that cannot
	/// see the <c>statusCode</c> passed at the call site — so every <c>TypedResults.Problem(..., 501)</c> documents
	/// itself as a 500. Left alone, all three generated clients would be unable to tell "not implemented" or "bad
	/// request" from a server crash.
	/// </remarks>
	internal static RouteHandlerBuilder ProducesProblemCodes(this RouteHandlerBuilder builder, int[] statusCodes)
	{
		foreach (int statusCode in statusCodes)
		{
			_ = builder.ProducesProblem(statusCode);
		}

		return builder;
	}

	/// <summary>Bounds a caller-supplied page size.</summary>
	/// <param name="pageSize">The requested size, or <see langword="null"/> for the default.</param>
	/// <returns>A size within the supported range.</returns>
	/// <remarks>An unbounded page size lets one request ask the store for every row it has.</remarks>
	internal static int ClampPageSize(int? pageSize)
		=> pageSize is > 0 ? Math.Min(pageSize.Value, MAX_PAGE_SIZE) : DEFAULT_PAGE_SIZE;

	/// <summary>Reads the list's <c>sort</c> parameter.</summary>
	/// <param name="sort">The raw value, or <see langword="null"/> when it was not sent.</param>
	/// <param name="descending">Whether newest first was asked for.</param>
	/// <returns><see langword="true"/> if the value is absent or recognized.</returns>
	/// <remarks>An unknown value is rejected rather than read as the default, which would hand back the opposite end of the list.</remarks>
	private static bool TryParseSort(string? sort, out bool descending)
	{
		descending = string.Equals(sort, SORT_CREATED_DESCENDING, StringComparison.OrdinalIgnoreCase);
		return descending
			|| string.IsNullOrEmpty(sort)
			|| string.Equals(sort, SORT_CREATED_ASCENDING, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>Determines whether every status in a purge filter is terminal.</summary>
	/// <param name="statuses">The statuses to check, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="statuses"/> is non-empty and every entry is terminal.</returns>
	/// <remarks>
	/// A <see langword="null"/> or empty list is rejected rather than treated as "no filter" -- see the caller's
	/// remarks on why an unfiltered bulk purge is unsafe.
	/// </remarks>
	private static bool IsTerminalOnly(IReadOnlyList<WorkflowStatus>? statuses)
		=> statuses is { Count: > 0 } && statuses.All(status => status.IsTerminal());

	/// <summary>Parses repeated <c>tag=key:value</c> query parameters into a filter dictionary.</summary>
	/// <param name="rawTags">The raw <c>tag</c> query values, or <see langword="null"/>.</param>
	/// <param name="tags">The parsed filter, or <see langword="null"/> when <paramref name="rawTags"/> is empty or absent.</param>
	/// <param name="malformedTag">The first entry that could not be parsed, when this returns <see langword="false"/>.</param>
	/// <returns><see langword="true"/> if every entry parsed; <see langword="false"/> on the first one that did not.</returns>
	/// <remarks>
	/// Splits on the first <c>:</c> only, so a value itself containing <c>:</c> (a URL, a timestamp) round-trips
	/// intact. A later entry repeating an earlier entry's key overwrites it rather than erroring -- <see cref="WorkflowQuery.Tags"/>
	/// has no way to express "either of these", so the caller's last word wins, same as an ordinary query-string override.
	/// </remarks>
	private static bool TryParseTagFilters(string[]? rawTags, out IReadOnlyDictionary<string, string>? tags, out string? malformedTag)
	{
		tags = null;
		malformedTag = null;

		if (rawTags is not { Length: > 0 })
		{
			return true;
		}

		Dictionary<string, string> parsed = new(StringComparer.Ordinal);
		foreach (string rawTag in rawTags)
		{
			int separatorIndex = rawTag.IndexOf(':', StringComparison.Ordinal);
			if (separatorIndex <= 0 || separatorIndex == rawTag.Length - 1)
			{
				malformedTag = rawTag;
				return false;
			}

			parsed[rawTag[..separatorIndex]] = rawTag[(separatorIndex + 1)..];
		}

		tags = parsed;
		return true;
	}

	/// <summary>Builds an absolute-path URL under the configured route prefix.</summary>
	/// <remarks>
	/// The prefix is operator-configurable, so a hardcoded "/api" would emit a Location header that 404s on any
	/// deployment that changed it -- and a wrong Location is worse than none, because clients follow it.
	/// </remarks>
	internal static string RouteFor(HttpContext context, string taskHub, string relative)
	{
		string prefix = context.RequestServices.GetRequiredService<WorkflowApiOptions>().RoutePrefix.TrimEnd('/');
		return $"{prefix}/{Uri.EscapeDataString(taskHub)}/{relative}";
	}

	/// <summary>Builds the URL of one workflow instance.</summary>
	/// <remarks>
	/// The id is escaped as one path segment, which is how the client sends it and how a caller that follows the URL
	/// will send it back: unescaped, an id with a slash, a space, a question mark, a hash or a percent sign would name a
	/// different resource or none.
	/// </remarks>
	internal static string InstanceRouteFor(HttpContext context, string taskHub, string instanceId)
		=> RouteFor(context, taskHub, $"workflows/{Uri.EscapeDataString(instanceId)}");

	/// <summary>Builds the URL of one durable entity, its name and key each escaped as one path segment.</summary>
	/// <remarks>See <see cref="InstanceRouteFor"/> for why.</remarks>
	internal static string EntityRouteFor(HttpContext context, string taskHub, string entityName, string entityKey)
		=> RouteFor(context, taskHub, $"entities/{Uri.EscapeDataString(entityName)}/{Uri.EscapeDataString(entityKey)}");

	private static bool HubExists(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not null;

	private static IWorkflowStateStore? ResolveState(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) as IWorkflowStateStore;

	private static IWorkflowEntityStore? ResolveEntities(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) as IWorkflowEntityStore;

	private static IWorkflowInsightsStore? ResolveInsights(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) as IWorkflowInsightsStore;

	private static IWorkflowClient? ResolveClient(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowClient>(taskHub);
}
