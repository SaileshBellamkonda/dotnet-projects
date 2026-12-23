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

	/// <summary>The answer to a restricted caller on a store that does not apply name patterns.</summary>
	internal static ProblemHttpResult NameFilteringUnavailable()
		=> TypedResults.Problem(
			"The caller is restricted to some workflow names, and the configured store for this task hub does not apply them.",
			statusCode: StatusCodes.Status403Forbidden);

	/// <summary>Reads the name patterns a query must carry for the caller of a request.</summary>
	/// <returns>
	/// A task completing with <see langword="true"/> when the store may be asked, with the patterns then
	/// <see langword="null"/> for an unrestricted caller, and otherwise the caller's patterns, which may be empty. A task
	/// completing with <see langword="false"/> means the caller is restricted and the store of the hub does not declare that
	/// it applies patterns, so the route must be refused.
	/// </returns>
	/// <remarks>
	/// The patterns come only from <see cref="WorkflowNameAccess"/>, never from the request. The marker is asked of the
	/// keyed store of the hub, the object the route reads from, because a store that ignores the patterns answers with
	/// every instance.
	/// </remarks>
	internal static async Task<(bool CanServe, IReadOnlyList<string>? Patterns)> ResolveNamePatternsAsync(
		this HttpContext context,
		string taskHub,
		CancellationToken cancellationToken)
	{
		IReadOnlyList<string> patterns = await WorkflowNameAccess.GetPatternsAsync(context, taskHub, cancellationToken).ConfigureAwait(false);
		if (WorkflowNamePatterns.IsUnrestricted(patterns))
		{
			return (true, null);
		}

		return context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is IWorkflowNameFilteringStore
			? (true, patterns)
			: (false, null);
	}

	/// <summary>Reads the name patterns of a caller that is restricted to some names.</summary>
	/// <returns>A task completing with the patterns, or <see langword="null"/> for an unrestricted caller.</returns>
	/// <remarks>
	/// For a read by id, which the store has no pattern for: the handler checks the names of what the store returns, so
	/// the store needs no marker.
	/// </remarks>
	internal static async Task<IReadOnlyList<string>?> GetRestrictedPatternsAsync(this HttpContext context, string taskHub, CancellationToken cancellationToken)
	{
		IReadOnlyList<string> patterns = await WorkflowNameAccess.GetPatternsAsync(context, taskHub, cancellationToken).ConfigureAwait(false);
		return WorkflowNamePatterns.IsUnrestricted(patterns) ? null : patterns;
	}

	/// <summary>Reports whether the execution of an instance is one a restricted caller may see.</summary>
	/// <returns>A task completing with <see langword="false"/> for an execution that is missing or whose names are not allowed.</returns>
	/// <remarks>
	/// A hidden execution and a missing one give the same answer, so a caller cannot tell them apart. The state read is by
	/// the id the route was given, so it is the named execution that is checked, not only the current one.
	/// </remarks>
	internal static async Task<bool> IsExecutionVisibleAsync(
		IWorkflowStateStore store,
		IReadOnlyList<string> patterns,
		string instanceId,
		string? executionId,
		CancellationToken cancellationToken)
	{
		WorkflowSnapshot? snapshot = await store.GetWorkflowStateAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
		return snapshot is not null && WorkflowNamePatterns.IsExecutionAllowed(patterns, snapshot.Name, snapshot.Instance.InstanceId);
	}

	private static bool HubExists(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not null;

	internal static IWorkflowStateStore? ResolveState(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) as IWorkflowStateStore;

	private static IWorkflowEntityStore? ResolveEntities(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) as IWorkflowEntityStore;

	private static IWorkflowInsightsStore? ResolveInsights(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) as IWorkflowInsightsStore;

	private static IWorkflowClient? ResolveClient(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowClient>(taskHub);
}
