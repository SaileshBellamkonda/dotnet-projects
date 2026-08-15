// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Defines the HTTP client interface for the workflow REST API.
/// </summary>
/// <remarks>
/// <strong>Hand-written Refit rather than a generated client.</strong> <c>docs/dev/code-standards.md</c> requires Refit
/// attributes on every HTTP interface in this solution, and no OpenAPI generator emits them — so generating would
/// have introduced a second client style into a repository that mandates one. What keeps this honest is the API's
/// committed contract snapshot: every operation below corresponds to one line of
/// <c>Goldens/OpenApiContract.txt</c>, and a server change that alters a route, an operation, or a status code
/// fails that snapshot before it can silently diverge from this file.
/// <para>
/// Every method returns <see cref="ApiResponse{T}"/> rather than the payload directly, so callers can read the
/// status code and headers. That is not incidental: the list operation carries its total in <c>X-Total-Count</c>,
/// and several operations answer <c>501</c> for a capability the deployment does not have — both invisible to a
/// caller handed only a deserialized body.
/// </para>
/// <para>
/// <c>taskHub</c> appears on every operation but the hub list because the API is multi-tenant by route. An unknown hub
/// answers <c>404</c>, never another tenant's data.
/// </para>
/// <para>
/// Every time in a query string is sent in the round-trip <c>O</c> format, because Refit's default rendering drops the
/// fraction of a second and would move an inclusive bound.
/// </para>
/// <para>
/// <strong>An instance id, an entity name and an entity key travel as one path segment.</strong> A <c>/</c> in one is sent
/// as <c>%2F</c> and a <c>%</c> as <c>%25</c>, so <c>orders/2026/7</c> and the literal id <c>orders%2F2026%2F7</c> stay two
/// ids, and the API reads each back exactly as given. A proxy in front of the API that decodes <c>%2F</c> before it passes
/// the request on breaks this: the routes that take an instance id answer <c>404</c> for an id with a slash, and an id or key
/// that then equals a word of a route, such as <c>x/executions</c>, can be read as another resource. The proxy has to pass
/// <c>%2F</c> through unchanged. <c>.</c> and <c>..</c> cannot be sent as an id or key, because a path segment of dots is
/// removed from an address before the API reads it; starting or restarting an instance with one of them as its id is
/// refused with <c>400</c>, but a child started by workflow code or an instance created through the store plane can still
/// have one, and is listed but not addressable. An id equal to a literal word of a neighbouring route cannot always be read at
/// its own address: <c>GET /workflows/counts</c> is the counts route, and an entity key of exactly <c>backlog</c> reads the
/// backlog route with no key (<c>400</c>).
/// </para>
/// </remarks>
[Headers("Accept: application/json")]
public interface IWorkflowApiClient
{
	/// <summary>Lists the task hubs the deployment serves that the caller may reach.</summary>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the hubs, ordered by name; <c>401</c> for a caller presenting an API key rather than a bearer
	/// token; or <c>403</c> without the <see cref="WorkflowApiPolicyNames.HUBS_LIST"/> scope.
	/// </returns>
	/// <remarks>A token restricted to some hubs by its <c>workflow_hub</c> claim is told only about those.</remarks>
	[Get("/v1/api/hubs")]
	Task<ApiResponse<HubListResponse>> ListHubsAsync(CancellationToken cancellationToken = default);

	/// <summary>Describes the endpoints, features, and per-caller permissions available for a task hub.</summary>
	/// <param name="taskHub">The task hub to describe.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the entrypoint document, or a <c>404</c> for an unknown hub.</returns>
	/// <remarks>
	/// Call once and cache the result — see <see cref="EntrypointResponse"/>'s remarks. This is what every client
	/// drives nav and action visibility from, so an unsupported or unauthorized action can be absent rather than
	/// merely disabled.
	/// </remarks>
	[Get("/v1/api/{taskHub}")]
	Task<ApiResponse<EntrypointResponse>> GetEntrypointAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Lists and searches workflow instances.</summary>
	/// <param name="taskHub">The task hub to query.</param>
	/// <param name="namePrefix">Restricts results to workflows whose name starts with this. A prefix, never a pattern.</param>
	/// <param name="instanceIdPrefix">Restricts results to instances whose id starts with this.</param>
	/// <param name="runtimeStatus">Restricts results to instances in one of these statuses, by published name; omit for every status.</param>
	/// <param name="tag">Restricts results to instances carrying every one of these tags, each as <c>key:value</c>; omit for no tag filter.</param>
	/// <param name="createdTimeFrom">Earliest creation time, inclusive.</param>
	/// <param name="createdTimeTo">The time every creation time must be before; the bound itself is excluded.</param>
	/// <param name="pageSize">Rows per page. The server clamps this.</param>
	/// <param name="continuationToken">The token from a prior page, or <see langword="null"/> for the first.</param>
	/// <param name="includeTotal">Whether to compute the total and return it in <c>X-Total-Count</c>.</param>
	/// <param name="includeEntities">
	/// Whether durable entities (instance ids shaped <c>@name@key</c>) are listed and counted too; omitted or
	/// <see langword="false"/> leaves them out.
	/// </param>
	/// <param name="completedTimeFrom">Earliest completion time, inclusive. An instance that has not completed never matches.</param>
	/// <param name="completedTimeTo">The time every completion time must be before; the bound itself is excluded.</param>
	/// <param name="sort"><c>createdAsc</c> (the default) for oldest first, <c>createdDesc</c> for newest first.</param>
	/// <param name="includeHidden">
	/// Whether hidden instances are listed and counted too; omitted or <see langword="false"/> leaves them out. Offer it only where
	/// <see cref="EntrypointResponse.Features"/> reports <see cref="WorkflowApiFeatureNames.WORKFLOW_HIDDEN"/>.
	/// </param>
	/// <param name="cancellationToken">A token to observe while querying.</param>
	/// <returns>
	/// A task completing with one page of instances, or a <c>400</c> response for a malformed <paramref name="tag"/> entry,
	/// an unknown <paramref name="sort"/>, or a <paramref name="continuationToken"/> issued for the other order.
	/// </returns>
	/// <remarks>
	/// Keyset-paginated: follow <c>ContinuationToken</c> rather than an offset. <paramref name="includeTotal"/> is
	/// opt-in because the total costs a second aggregate over the whole filtered set, which page-walking callers
	/// should not pay per page. <paramref name="runtimeStatus"/> is a string, not an enum, matching
	/// <see cref="WorkflowInstanceResponse.Status"/>'s own forward-compat convention -- this project declares no
	/// dependency on the engine's own status type.
	/// </remarks>
	[Get("/v1/api/{taskHub}/workflows")]
	Task<ApiResponse<WorkflowPageResponse>> ListWorkflowsAsync(
		string taskHub,
		[Query] string? namePrefix = null,
		[Query] string? instanceIdPrefix = null,
		[Query(CollectionFormat.Multi)] string[]? runtimeStatus = null,
		[Query(CollectionFormat.Multi)] string[]? tag = null,
		[Query(Format = "O")] DateTimeOffset? createdTimeFrom = null,
		[Query(Format = "O")] DateTimeOffset? createdTimeTo = null,
		[Query] int? pageSize = null,
		[Query] string? continuationToken = null,
		[Query] bool? includeTotal = null,
		[Query] bool? includeEntities = null,
		[Query(Format = "O")] DateTimeOffset? completedTimeFrom = null,
		[Query(Format = "O")] DateTimeOffset? completedTimeTo = null,
		[Query] string? sort = null,
		[Query] bool? includeHidden = null,
		CancellationToken cancellationToken = default);

	/// <summary>Counts workflow instances matching a filter, grouped by run status.</summary>
	/// <param name="taskHub">The task hub to count within.</param>
	/// <param name="namePrefix">Restricts the count to workflows whose name starts with this.</param>
	/// <param name="instanceIdPrefix">Restricts the count to instances whose id starts with this.</param>
	/// <param name="runtimeStatus">Restricts the count to instances in one of these statuses, by published name; omit for every status.</param>
	/// <param name="tag">Restricts the count to instances carrying every one of these tags, each as <c>key:value</c>; omit for no tag filter.</param>
	/// <param name="createdTimeFrom">Earliest creation time, inclusive.</param>
	/// <param name="createdTimeTo">The time every creation time must be before; the bound itself is excluded.</param>
	/// <param name="includeEntities">
	/// Whether durable entities are counted too; omitted or <see langword="false"/> leaves them out, matching
	/// <see cref="ListWorkflowsAsync"/>.
	/// </param>
	/// <param name="completedTimeFrom">Earliest completion time, inclusive. An instance that has not completed never matches.</param>
	/// <param name="completedTimeTo">The time every completion time must be before; the bound itself is excluded.</param>
	/// <param name="includeHidden">
	/// Whether hidden instances are counted too; omitted or <see langword="false"/> leaves them out. Offer it only where
	/// <see cref="EntrypointResponse.Features"/> reports <see cref="WorkflowApiFeatureNames.WORKFLOW_HIDDEN"/>.
	/// </param>
	/// <param name="cancellationToken">A token to observe while counting.</param>
	/// <returns>A task completing with the per-status counts, or a <c>400</c> response for a malformed <paramref name="tag"/> entry.</returns>
	/// <remarks>
	/// Takes the same filter vocabulary as <see cref="ListWorkflowsAsync"/> on purpose, so a dashboard's totals
	/// cannot disagree with the table beneath them. Use this for a breakdown; use <c>includeTotal</c> on the list
	/// when only the single total is needed.
	/// </remarks>
	[Get("/v1/api/{taskHub}/workflows/counts")]
	Task<ApiResponse<WorkflowCountsResponse>> CountWorkflowsAsync(
		string taskHub,
		[Query] string? namePrefix = null,
		[Query] string? instanceIdPrefix = null,
		[Query(CollectionFormat.Multi)] string[]? runtimeStatus = null,
		[Query(CollectionFormat.Multi)] string[]? tag = null,
		[Query(Format = "O")] DateTimeOffset? createdTimeFrom = null,
		[Query(Format = "O")] DateTimeOffset? createdTimeTo = null,
		[Query] bool? includeEntities = null,
		[Query(Format = "O")] DateTimeOffset? completedTimeFrom = null,
		[Query(Format = "O")] DateTimeOffset? completedTimeTo = null,
		[Query] bool? includeHidden = null,
		CancellationToken cancellationToken = default);

	/// <summary>Counts the workflows created and completed in each interval of a time range.</summary>
	/// <param name="taskHub">The task hub to count within.</param>
	/// <param name="timeFrom">The start of the range, inclusive. Intervals are aligned on it.</param>
	/// <param name="timeTo">The end of the range, exclusive.</param>
	/// <param name="bucket">The length of each interval: a whole number of seconds, at least one.</param>
	/// <param name="namePrefix">Restricts the counts to workflows whose name starts with this.</param>
	/// <param name="tag">Restricts the counts to instances carrying every one of these tags, each as <c>key:value</c>; omit for no tag filter.</param>
	/// <param name="includeHidden">
	/// Whether hidden instances are counted too; omitted or <see langword="false"/> leaves them out. Offer it only where
	/// <see cref="EntrypointResponse.Features"/> reports <see cref="WorkflowApiFeatureNames.WORKFLOW_HIDDEN"/>.
	/// </param>
	/// <param name="cancellationToken">A token to observe while counting.</param>
	/// <returns>
	/// A task completing with every interval of the range, empty ones included; <c>400</c> for a range or interval that
	/// is invalid or needs more than 500 intervals; or <c>501</c> when the deployment's store cannot produce a trend.
	/// </returns>
	/// <remarks>Entities are never counted, and each instance counts once, by its current execution.</remarks>
	[Get("/v1/api/{taskHub}/workflows/counts/trend")]
	Task<ApiResponse<WorkflowTrendResponse>> GetWorkflowTrendAsync(
		string taskHub,
		[Query(Format = "O"), AliasAs("from")] DateTimeOffset timeFrom,
		[Query(Format = "O"), AliasAs("to")] DateTimeOffset timeTo,
		[Query] TimeSpan bucket,
		[Query] string? namePrefix = null,
		[Query(CollectionFormat.Multi)] string[]? tag = null,
		[Query] bool? includeHidden = null,
		CancellationToken cancellationToken = default);

	/// <summary>Lists the recent runs of one workflow with where each of their steps stands.</summary>
	/// <param name="taskHub">The task hub to query.</param>
	/// <param name="name">The workflow name, matched whole and with regard to case.</param>
	/// <param name="limit">The most runs to return: 25 when omitted, and never more than 100.</param>
	/// <param name="includeHidden">
	/// Whether hidden instances are listed too; omitted or <see langword="false"/> leaves them out. Offer it only where
	/// <see cref="EntrypointResponse.Features"/> reports <see cref="WorkflowApiFeatureNames.WORKFLOW_HIDDEN"/>.
	/// </param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the runs, newest first; <c>400</c> without a name; or <c>501</c> when the deployment's store
	/// cannot list runs.
	/// </returns>
	/// <remarks>
	/// A run is the current execution of an instance; entities are never listed. Each run's steps are read from the start of
	/// its history, and a longer history marks the run as truncated. Offer this only where
	/// <see cref="EntrypointResponse.Features"/> reports <see cref="WorkflowApiFeatureNames.WORKFLOW_RUNS"/>; it takes both
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_LIST"/> and <see cref="WorkflowApiPolicyNames.WORKFLOWS_READ"/>.
	/// </remarks>
	[Get("/v1/api/{taskHub}/runs")]
	Task<ApiResponse<WorkflowRunsResponse>> ListWorkflowRunsAsync(
		string taskHub,
		[Query] string name,
		[Query] int? limit = null,
		[Query] bool? includeHidden = null,
		CancellationToken cancellationToken = default);

	/// <summary>Lists the direct child workflows of one execution of an instance.</summary>
	/// <param name="taskHub">The task hub holding the parent.</param>
	/// <param name="instanceId">The parent instance.</param>
	/// <param name="executionId">The parent execution, or <see langword="null"/> for the current one.</param>
	/// <param name="pageSize">Rows per page. The server clamps this.</param>
	/// <param name="continuationToken">The token from a prior page, or <see langword="null"/> for the first.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with one page of children, oldest first; <c>404</c> for an unknown instance or execution;
	/// <c>400</c> for a token of another list; or <c>501</c> when the deployment's store cannot list them.
	/// </returns>
	/// <remarks>
	/// Hidden children are always listed, and a child is listed from its creation, before it has run a turn. Follow
	/// <c>ContinuationToken</c> to the end, as a page may hold
	/// fewer rows than asked for. Offer this only where <see cref="EntrypointResponse.Features"/> reports
	/// <see cref="WorkflowApiFeatureNames.WORKFLOW_CHILDREN"/>; it takes both
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_LIST"/> and <see cref="WorkflowApiPolicyNames.WORKFLOWS_READ"/>.
	/// </remarks>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/children")]
	Task<ApiResponse<WorkflowPageResponse>> ListChildWorkflowsAsync(
		string taskHub,
		string instanceId,
		[Query] string? executionId = null,
		[Query] int? pageSize = null,
		[Query] string? continuationToken = null,
		CancellationToken cancellationToken = default);

	/// <summary>Opens the server-sent event stream of one workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to follow.</param>
	/// <param name="cancellationToken">A token to observe while the request is sent.</param>
	/// <returns>
	/// A task completing, as soon as the response headers have arrived, with the response itself: <c>200</c> and a body
	/// that stays open; <c>404</c> for an unknown instance; or <c>501</c> when the deployment's store has no change feed.
	/// The caller owns and disposes it.
	/// </returns>
	/// <remarks>
	/// <strong>Raw on purpose</strong>: a stream cannot be a deserialized body, and Refit hands the response over unread, so
	/// that nothing waits for the end of a body that has none. Read it with
	/// <see cref="WorkflowApiEventExtensions.WatchWorkflowEventsAsync"/>, which parses the stream and disposes the response.
	/// The request asks for <c>text/event-stream</c>, which a forwarder in front of the API needs to know that a quiet
	/// connection is meant to be one. Offer this only where <see cref="EntrypointResponse.Features"/> reports
	/// <see cref="WorkflowApiFeatureNames.WORKFLOW_EVENTS"/>; it requires
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_READ"/>.
	/// </remarks>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/events")]
	[Headers("Accept: text/event-stream")]
	Task<HttpResponseMessage> OpenWorkflowEventsAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Reads a workflow instance's current execution.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the instance, or a <c>404</c> response.</returns>
	/// <remarks>A hidden instance is returned like any other.</remarks>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}")]
	Task<ApiResponse<WorkflowInstanceResponse>> GetWorkflowAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Lists every execution generation of a workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance whose executions to list.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the instance's executions.</returns>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/executions")]
	Task<ApiResponse<IReadOnlyList<WorkflowInstanceResponse>>> ListWorkflowExecutionsAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Reads one execution's recorded history.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance whose history to read.</param>
	/// <param name="executionId">The execution generation to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the execution's history, oldest first.</returns>
	/// <remarks>
	/// Each event carries typed common fields plus <c>Raw</c>, which holds the event exactly as stored. Read
	/// <c>Raw</c> for anything the typed fields do not cover; there are more than twenty record types.
	/// </remarks>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/executions/{executionId}/history")]
	Task<ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>>> GetWorkflowHistoryAsync(
		string taskHub,
		string instanceId,
		string executionId,
		CancellationToken cancellationToken = default);

	/// <summary>Reads part of one execution's history, optionally as a summary.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance whose history to read.</param>
	/// <param name="executionId">The execution generation to read.</param>
	/// <param name="afterSequence">Only events with a higher sequence number are returned, or <see langword="null"/> to start at the first.</param>
	/// <param name="pageSize">The most events to return, which the server clamps, or <see langword="null"/> for every remaining one.</param>
	/// <param name="summary">
	/// <see langword="true"/> to return each event's payload as <see cref="WorkflowHistoryEventResponse.PayloadPreview"/>
	/// and <see cref="WorkflowHistoryEventResponse.PayloadSize"/> instead of in <see cref="WorkflowHistoryEventResponse.Raw"/>.
	/// </param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the events, oldest first, or a <c>404</c> response for an unknown execution.</returns>
	/// <remarks>
	/// A full page carries an <c>X-Next-Sequence</c> header: pass its value as <paramref name="afterSequence"/> to read
	/// what follows. Against a server that predates these parameters the whole history is returned in full.
	/// </remarks>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/executions/{executionId}/history")]
	Task<ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>>> GetWorkflowHistoryPageAsync(
		string taskHub,
		string instanceId,
		string executionId,
		[Query] long? afterSequence = null,
		[Query] int? pageSize = null,
		[Query] bool? summary = null,
		CancellationToken cancellationToken = default);

	/// <summary>Reads one history event in full.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance whose history to read.</param>
	/// <param name="executionId">The execution generation to read.</param>
	/// <param name="sequenceNumber">The event's <see cref="WorkflowHistoryEventResponse.SequenceNumber"/>.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the event, or a <c>404</c> response when there is none with that sequence number.</returns>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/executions/{executionId}/history/{sequenceNumber}")]
	Task<ApiResponse<WorkflowHistoryEventResponse>> GetWorkflowHistoryEventAsync(
		string taskHub,
		string instanceId,
		string executionId,
		long sequenceNumber,
		CancellationToken cancellationToken = default);

	/// <summary>Reads part of what one execution's workflow and steps logged, oldest first.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance whose log to read.</param>
	/// <param name="executionId">The execution generation to read.</param>
	/// <param name="afterSequence">Only entries with a higher sequence number are returned, or <see langword="null"/> to start at the first.</param>
	/// <param name="taskId">Only the entries of this step task, or <see langword="null"/> for the workflow's and every step's.</param>
	/// <param name="level">The least severe level to return, <c>Trace</c> to <c>Critical</c>, or <see langword="null"/> for every level.</param>
	/// <param name="pageSize">The most entries to return, which the server clamps, or <see langword="null"/> for its default page.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the entries; a <c>404</c> response for an unknown execution, <c>400</c> for an unknown level,
	/// <c>403</c> without the <see cref="WorkflowApiPolicyNames.LOGS_READ"/> scope, which reading the instance does not
	/// include, or <c>501</c> when the hub's store keeps no logs (see <see cref="WorkflowApiFeatureNames.WORKFLOW_LOGS"/>).
	/// </returns>
	/// <remarks>
	/// Every page with entries carries an <c>X-Next-Sequence</c> header, however short it is, and a page without entries
	/// carries none: pass its value as <paramref name="afterSequence"/> until then, not until a page is shorter than asked
	/// for. To follow a running execution, pass the <see cref="WorkflowLogEntryResponse.SequenceNumber"/> of the last entry
	/// received. Entries are kept per execution, and only by workers that capture them.
	/// </remarks>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/executions/{executionId}/logs")]
	Task<ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>>> GetWorkflowLogsAsync(
		string taskHub,
		string instanceId,
		string executionId,
		[Query] long? afterSequence = null,
		[Query] int? taskId = null,
		[Query] string? level = null,
		[Query] int? pageSize = null,
		CancellationToken cancellationToken = default);

	/// <summary>Reads what the instance's current execution is waiting for.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with what is pending, or a <c>404</c> response for an unknown instance.</returns>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/pending")]
	Task<ApiResponse<WorkflowPendingResponse>> GetWorkflowPendingAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Reads which of the instance's scheduled steps are queued and which are running.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the steps, or a <c>404</c> response for an unknown instance.</returns>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/pending/steps")]
	Task<ApiResponse<WorkflowPendingStepsResponse>> GetWorkflowPendingStepsAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Starts a workflow instance.</summary>
	/// <param name="taskHub">The task hub to start it in.</param>
	/// <param name="request">What to start.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task completing with the new instance's identity, or <c>409</c> when the id is taken.</returns>
	[Post("/v1/api/{taskHub}/workflows")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<StartWorkflowResponse>> StartWorkflowAsync(string taskHub, [Body] StartWorkflowRequest request, CancellationToken cancellationToken = default);

	/// <summary>Requests termination of a workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to terminate.</param>
	/// <param name="request">The reason, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the request is queued.</returns>
	/// <remarks>Accepted, not applied: the instance may still be mid-turn when this returns.</remarks>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/terminate")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> TerminateWorkflowAsync(string taskHub, string instanceId, [Body] ControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Suspends a running workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to suspend.</param>
	/// <param name="request">The reason, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the request is queued.</returns>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/suspend")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SuspendWorkflowAsync(string taskHub, string instanceId, [Body] ControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Resumes a suspended workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to resume.</param>
	/// <param name="request">The reason, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the request is queued.</returns>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/resume")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> ResumeWorkflowAsync(string taskHub, string instanceId, [Body] ControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Rewinds a failed workflow instance so it can be retried.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to rewind.</param>
	/// <param name="request">The reason, recorded in the new execution's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the request is queued.</returns>
	/// <remarks>Takes effect only on an instance that is not running.</remarks>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/rewind")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> RewindWorkflowAsync(string taskHub, string instanceId, [Body] ControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Reports what running a finished execution again from one of its tasks would do, without doing it.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The finished instance.</param>
	/// <param name="expectedExecutionId">The execution the task was picked in.</param>
	/// <param name="sequenceNumber">The <see cref="WorkflowHistoryEventResponse.SequenceNumber"/> of the record that scheduled the picked task.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with what would happen, or with the response <see cref="RerunWorkflowAsync"/> would be refused
	/// with: <c>404</c>, <c>409</c> or <c>501</c>.
	/// </returns>
	/// <remarks>
	/// Read from the persisted history: what reached the instance after it finished is not seen, and the worker, which
	/// also replays the history with the registered workflow, may still refuse. Needs both
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_READ"/> and <see cref="WorkflowApiPolicyNames.WORKFLOWS_CONTROL"/>,
	/// where <see cref="RerunWorkflowAsync"/> needs the second only.
	/// </remarks>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/rerun/preview")]
	Task<ApiResponse<RerunPreviewResponse>> PreviewRerunWorkflowAsync(
		string taskHub,
		string instanceId,
		[Query] string expectedExecutionId,
		[Query] long sequenceNumber,
		CancellationToken cancellationToken = default);

	/// <summary>Asks for a finished execution to be run again from one of its tasks, in a new execution.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The finished instance.</param>
	/// <param name="request">The picked task, the execution it was picked in, and the reason.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>
	/// A task completing with <c>202</c> once the request is queued; <c>404</c> for an unknown instance; <c>400</c> without
	/// an execution id; <c>409</c> when the instance is not completed, failed or terminated, has moved on from the
	/// execution, or the task cannot be run again; or <c>501</c> when the deployment cannot run an execution again.
	/// </returns>
	/// <remarks>
	/// The picked task and everything recorded in a later turn run again, side effects included. Accepted, not applied:
	/// the worker may still refuse, which it only logs. A <c>409</c> or <c>501</c> problem names the reason in its
	/// <c>refusal</c> member when there is one. Offer this only where <see cref="EntrypointResponse.Features"/> reports
	/// <see cref="WorkflowApiFeatureNames.WORKFLOW_RERUN"/>.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/rerun")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> RerunWorkflowAsync(string taskHub, string instanceId, [Body] RerunWorkflowRequest request, CancellationToken cancellationToken = default);

	/// <summary>Requests termination of several workflow instances.</summary>
	/// <param name="taskHub">The task hub holding the instances.</param>
	/// <param name="request">The instances and the reason, recorded in each one's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with one outcome per id, or a <c>400</c> response for no ids or more than 100.</returns>
	/// <remarks>
	/// An <c>Accepted</c> outcome means queued, not applied. Waits for the long request timeout
	/// (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): the API reads and queues the instances one after the other, up to 100.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/terminate")]
	[Headers("Content-Type: application/json", WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<BulkControlResponse>> TerminateWorkflowsAsync(string taskHub, [Body] BulkControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Suspends several running workflow instances.</summary>
	/// <param name="taskHub">The task hub holding the instances.</param>
	/// <param name="request">The instances and the reason, recorded in each one's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with one outcome per id, or a <c>400</c> response for no ids or more than 100.</returns>
	/// <remarks>
	/// An <c>Accepted</c> outcome means queued, not applied. Waits for the long request timeout
	/// (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): the API reads and queues the instances one after the other, up to 100.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/suspend")]
	[Headers("Content-Type: application/json", WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<BulkControlResponse>> SuspendWorkflowsAsync(string taskHub, [Body] BulkControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Resumes several suspended workflow instances.</summary>
	/// <param name="taskHub">The task hub holding the instances.</param>
	/// <param name="request">The instances and the reason, recorded in each one's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with one outcome per id, or a <c>400</c> response for no ids or more than 100.</returns>
	/// <remarks>
	/// An <c>Accepted</c> outcome means queued, not applied. Waits for the long request timeout
	/// (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): the API reads and queues the instances one after the other, up to 100.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/resume")]
	[Headers("Content-Type: application/json", WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<BulkControlResponse>> ResumeWorkflowsAsync(string taskHub, [Body] BulkControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Starts a new instance with a finished instance's name, version, input, tags and visibility.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The finished instance to run again. It is not changed.</param>
	/// <param name="request">The new instance's id and, optionally, another input.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>
	/// A task completing with the new instance's identity; <c>404</c> for an unknown instance; <c>400</c> for an input
	/// without <see cref="RestartWorkflowRequest.OverrideInput"/> or an unusable new id; or <c>409</c> when the instance
	/// has not finished, is a sub-workflow or an entity, has no recorded input to reuse, or the new id is taken.
	/// </returns>
	/// <remarks>
	/// The caller needs both <see cref="WorkflowApiPolicyNames.WORKFLOWS_CREATE"/> and
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_CONTROL"/>. A deadline and a deferred start are not carried over.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/restart")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<StartWorkflowResponse>> RestartWorkflowAsync(
		string taskHub,
		string instanceId,
		[Body] RestartWorkflowRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Raises an external event into a workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to raise the event into.</param>
	/// <param name="eventName">The event name the workflow is waiting on.</param>
	/// <param name="input">The event payload, forwarded byte-exact.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the event is queued, or with <c>409</c>, sending nothing, for an entity id.</returns>
	/// <remarks>
	/// Does not require anyone to be waiting. An event raised early is buffered until the workflow reaches its
	/// await; one raised for a name nothing waits on is recorded and never consumed. Neither is an error.
	/// <para>
	/// An id in <c>@name@key</c> form addresses a durable entity, and the API answers it <c>409</c>: an event raised at an
	/// entity would create it and choose its operation, which the signal policy guards, and this route has the
	/// raise-event policy only. Use <see cref="SignalEntityAsync"/>. An event raised at a workflow nobody has started is
	/// accepted, and is not delivered to an instance started under that id later if it was already due by then.
	/// </para>
	/// </remarks>
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1030:Use events where appropriate",
		Justification = "This raises a durable workflow event over HTTP; a CLR event is not a substitute for a queued message.")]
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/raiseEvent/{eventName}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> RaiseWorkflowEventAsync(
		string taskHub,
		string instanceId,
		string eventName,
		[Body] JsonElement? input,
		CancellationToken cancellationToken = default);

	/// <summary>Purges a single workflow instance and its history.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to purge.</param>
	/// <param name="cancellationToken">A token to observe while purging.</param>
	/// <returns>A task completing with what was deleted, <c>404</c> if absent, or <c>409</c> if it is not terminal.</returns>
	/// <remarks>Unrecoverable. A non-terminal instance is spared, not deleted — terminate it first.</remarks>
	[Delete("/v1/api/{taskHub}/workflows/{instanceId}")]
	Task<ApiResponse<PurgeResponse>> PurgeWorkflowAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Purges every workflow instance matching a filter, with its history.</summary>
	/// <param name="taskHub">The task hub to purge within.</param>
	/// <param name="request">Which instances to delete.</param>
	/// <param name="cancellationToken">A token to observe while purging.</param>
	/// <returns>
	/// A task completing with how many instances were deleted, or a <c>400</c> response when the statuses are empty or not
	/// all terminal, or the limit is negative.
	/// </returns>
	/// <remarks>
	/// Unrecoverable. Waits for the long request timeout (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): one
	/// call deletes every match, up to the request's limit, from every live partition.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/purge")]
	[Headers("Content-Type: application/json", WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<PurgeResponse>> PurgeWorkflowsAsync(
		string taskHub,
		[Body] PurgeWorkflowsRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Lists and searches durable entities.</summary>
	/// <param name="taskHub">The task hub to query.</param>
	/// <param name="instanceIdStartsWith">Restricts results to entity ids starting with this, e.g. <c>@counter@</c>.</param>
	/// <param name="includeState">Whether to return each entity's serialized state.</param>
	/// <param name="pageSize">Rows per page. The server clamps this.</param>
	/// <param name="continuationToken">The token from a prior page, or <see langword="null"/> for the first.</param>
	/// <param name="lockedOnly">
	/// <see langword="null"/> for every entity, <see langword="true"/> for locked entities only, or
	/// <see langword="false"/> for unlocked entities only.
	/// </param>
	/// <param name="includeTotal">
	/// Whether to count every entity the filter matches and return it in <c>X-Total-Count</c>. Answers <c>501</c> when
	/// the deployment's store cannot count them.
	/// </param>
	/// <param name="cancellationToken">A token to observe while querying.</param>
	/// <returns>A task completing with one page of entities.</returns>
	[Get("/v1/api/{taskHub}/entities")]
	Task<ApiResponse<EntityPageResponse>> ListEntitiesAsync(
		string taskHub,
		[Query] string? instanceIdStartsWith = null,
		[Query] bool? includeState = null,
		[Query] int? pageSize = null,
		[Query] string? continuationToken = null,
		[Query] bool? lockedOnly = null,
		[Query] bool? includeTotal = null,
		CancellationToken cancellationToken = default);

	/// <summary>Reads a durable entity's metadata and, optionally, its state.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="includeState">Whether to return the entity's serialized state.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the entity, or a <c>404</c> response.</returns>
	/// <remarks>
	/// The key is unconstrained — only the name rejects <c>@</c> — so it may hold <c>/</c>, which travels as <c>%2F</c> and
	/// reads back as the same key; the API also reads a key sent with a plain <c>/</c> as the same key. A key of exactly
	/// <c>.</c> or <c>..</c>, or of exactly <c>backlog</c>, cannot be read. See the remarks of <see cref="IWorkflowApiClient"/> for what a proxy has to pass through.
	/// </remarks>
	[Get("/v1/api/{taskHub}/entities/{entityName}/{entityKey}")]
	Task<ApiResponse<EntityResponse>> GetEntityAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Query] bool? includeState = null,
		CancellationToken cancellationToken = default);

	/// <summary>Lists the raw messages queued against a durable entity, oldest first. A peek, not a claim.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="limit">The maximum number of messages to return.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the queued messages, or a <c>404</c> response if no such entity exists.</returns>
	[Get("/v1/api/{taskHub}/entities/{entityName}/backlog/{entityKey}")]
	Task<ApiResponse<IReadOnlyList<EntityBacklogMessageResponse>>> GetEntityBacklogAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Query] int? limit = null,
		CancellationToken cancellationToken = default);

	/// <summary>Reports which entities are cleanup candidates. Reports only; deletes or unlocks nothing.</summary>
	/// <param name="taskHub">The task hub to scan.</param>
	/// <param name="request">Which kinds of candidate to look for.</param>
	/// <param name="cancellationToken">A token to observe while scanning.</param>
	/// <returns>A task completing with the candidates found.</returns>
	/// <remarks>
	/// Waits for the long request timeout (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): the scan goes through
	/// every entity of the hub and has no limit.
	/// </remarks>
	[Post("/v1/api/{taskHub}/entities/cleanup")]
	[Headers(WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<EntityCleanupResponse>> ListEntitiesForCleanupAsync(
		string taskHub,
		[Body] EntityCleanupRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Deletes the entities the request names that currently match an empty-entity cleanup filter. Unrecoverable.</summary>
	/// <param name="taskHub">The task hub to clean up.</param>
	/// <param name="request">The empty entities to delete, which it must name.</param>
	/// <param name="cancellationToken">A token to observe while deleting.</param>
	/// <returns>A task completing with the entities actually deleted, or a <c>400</c> response if the request names none.</returns>
	/// <remarks>
	/// There is no request that deletes "every entity that qualifies": the API refuses one without the ids, and the
	/// reviewed ids come from a prior <see cref="ListEntitiesForCleanupAsync"/> scan. Waits for the long request timeout
	/// (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): it locks and deletes the named entities from five tables.
	/// </remarks>
	[Post("/v1/api/{taskHub}/entities/cleanup/apply")]
	[Headers(WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<EntityCleanupApplyResponse>> ApplyEntityCleanupAsync(
		string taskHub,
		[Body] EntityCleanupApplyRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Force-releases a durable entity's critical section, held by an instance that will never call the ordinary release path.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="request">The reason, recorded in the entity's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once queued, <c>404</c> if no such entity exists, or <c>400</c> if it is not currently locked.</returns>
	/// <remarks>Accepted, not applied: the entity may not have processed the release yet when this returns.</remarks>
	[Post("/v1/api/{taskHub}/entities/{entityName}/forceReleaseLock/{entityKey}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> ForceReleaseEntityLockAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Body] ControlRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Signals a durable entity, creating it if it does not exist.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's registered name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="request">The operation, its input, and optionally the earliest delivery time.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>
	/// A task completing with <c>202</c> once queued; <c>400</c> for a bad name or no operation; or <c>501</c> when the
	/// deployment cannot signal entities.
	/// </returns>
	/// <remarks>Fire-and-forget: there is no reply, and an operation the entity does not know fails on the entity, not here.</remarks>
	[Post("/v1/api/{taskHub}/entities/{entityName}/signal/{entityKey}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SignalEntityAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Body] SignalEntityRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Calls a durable entity, creating it if it does not exist, through an instance whose output is its reply.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's registered name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="request">The operation and its input.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>
	/// A task completing with <c>202</c> and the instance that makes the call; <c>400</c> for a bad name or no operation;
	/// <c>403</c> without both the <see cref="WorkflowApiPolicyNames.ENTITIES_SIGNAL"/> and the
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_CREATE"/> scope; <c>404</c> for an unknown hub; or <c>501</c> when no
	/// healthy worker runs entity calls.
	/// </returns>
	/// <remarks>
	/// Poll <see cref="GetWorkflowAsync"/> until the instance finishes: its output is the reply, and it fails when the
	/// operation does.
	/// </remarks>
	[Post("/v1/api/{taskHub}/entities/{entityName}/call/{entityKey}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<StartWorkflowResponse>> CallEntityAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Body] CallEntityRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Lists the workers serving a task hub, the stale ones included.</summary>
	/// <param name="taskHub">The task hub to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the workers ordered by id; <c>403</c> without the
	/// <see cref="WorkflowApiPolicyNames.WORKERS_READ"/> scope; <c>404</c> for an unknown hub; or <c>501</c> when the hub
	/// keeps no worker registry.
	/// </returns>
	[Get("/v1/api/{taskHub}/workers")]
	Task<ApiResponse<IReadOnlyList<WorkerResponse>>> ListWorkersAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Lists the workflows and entities that healthy workers of a task hub can run.</summary>
	/// <param name="taskHub">The task hub to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with the definitions ordered by kind, name and version; <c>403</c> without the
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_CREATE"/> scope; <c>404</c> for an unknown hub; or <c>501</c> when the
	/// hub keeps no worker registry.
	/// </returns>
	/// <remarks>Only what a worker publishes is listed, so a worker that does not publish, or an older one, is absent.</remarks>
	[Get("/v1/api/{taskHub}/definitions")]
	Task<ApiResponse<IReadOnlyList<DefinitionResponse>>> ListDefinitionsAsync(string taskHub, CancellationToken cancellationToken = default);
}
