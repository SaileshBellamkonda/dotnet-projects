// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Answers every <see cref="IWorkflowApiClient"/> call with a settable, per-test <see cref="ApiResponse{T}"/>.
/// </summary>
/// <remarks>
/// Matches this repo's fakes-over-mocking-framework convention (<c>FakeWorkflowStore</c>/<c>FakeWorkflowClient</c>
/// in <c>Workflow.Api.Tests</c>): a hand-written implementation a test configures directly, rather than a
/// mocking library recording expectations.
/// <para>
/// Public, unlike its <c>Workflow.Api.Tests</c> siblings: <see cref="WorkflowUiTestContext"/> exposes it
/// through a <see langword="protected"/> property on a public base class, and a protected member's type must be at
/// least as accessible as the member itself.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Exposed through a protected property on the public WorkflowUiTestContext base class.")]
public sealed class FakeWorkflowApiClient : IWorkflowApiClient
{
	private int _eventStreamsOpened;

	/// <summary>Gets the calls made, as <c>operation:taskHub:instanceId</c>.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Calls { get; } = [];

	/// <summary>Gets or sets the response <see cref="GetEntrypointAsync"/> returns.</summary>
	/// <remarks>Defaults to every policy authorized, so existing tests that do not care about authorization see every action.</remarks>
	public ApiResponse<EntrypointResponse> GetEntrypointResponse { get; set; } = Ok(new EntrypointResponse
	{
		TaskHub = "default",
		Features = new Dictionary<string, bool>(StringComparer.Ordinal),
		Authorized = WorkflowApiPolicyNames.All.ToDictionary(policy => policy, static _ => true, StringComparer.Ordinal),
	});

	/// <summary>Gets or sets the response <see cref="ListHubsAsync"/> returns.</summary>
	public ApiResponse<HubListResponse> ListHubsResponse { get; set; } = Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }] });

	/// <summary>Gets or sets an answer <see cref="ListHubsAsync"/> waits for instead of <see cref="ListHubsResponse"/>.</summary>
	public Task<ApiResponse<HubListResponse>>? ListHubsPending { get; set; }

	/// <summary>Gets or sets the response <see cref="CallEntityAsync"/> returns.</summary>
	public ApiResponse<StartWorkflowResponse> CallEntityResponse { get; set; } = Ok(new StartWorkflowResponse { InstanceId = "call-1", ExecutionId = "e-1" });

	/// <summary>Gets or sets the response <see cref="ListWorkersAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<WorkerResponse>> ListWorkersResponse { get; set; } = Ok<IReadOnlyList<WorkerResponse>>([]);

	/// <summary>Gets or sets the response <see cref="ListDefinitionsAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<DefinitionResponse>> ListDefinitionsResponse { get; set; } = Ok<IReadOnlyList<DefinitionResponse>>([]);

	/// <summary>Gets or sets the response <see cref="ListWorkflowsAsync"/> returns.</summary>
	public ApiResponse<WorkflowPageResponse> ListWorkflowsResponse { get; set; } = Ok(new WorkflowPageResponse { Instances = [] });

	/// <summary>Gets or sets the response <see cref="CountWorkflowsAsync"/> returns.</summary>
	public ApiResponse<WorkflowCountsResponse> CountWorkflowsResponse { get; set; } = Ok(new WorkflowCountsResponse { CountsByStatus = new Dictionary<string, long>(StringComparer.Ordinal), Total = 0 });

	/// <summary>Gets or sets the response <see cref="GetWorkflowAsync"/> returns.</summary>
	public ApiResponse<WorkflowInstanceResponse> GetWorkflowResponse { get; set; } = NotFound<WorkflowInstanceResponse>();

	/// <summary>Gets or sets the response <see cref="ListWorkflowExecutionsAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<WorkflowInstanceResponse>> ListWorkflowExecutionsResponse { get; set; } = Ok<IReadOnlyList<WorkflowInstanceResponse>>([]);

	/// <summary>Gets or sets the response <see cref="GetWorkflowHistoryAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> GetWorkflowHistoryResponse { get; set; } = Ok<IReadOnlyList<WorkflowHistoryEventResponse>>([]);

	/// <summary>Gets or sets the response <see cref="GetWorkflowHistoryPageAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> GetWorkflowHistoryPageResponse { get; set; } = Ok<IReadOnlyList<WorkflowHistoryEventResponse>>([]);

	/// <summary>Gets or sets the response <see cref="GetWorkflowHistoryEventAsync"/> returns for a sequence number not in <see cref="HistoryEvents"/>.</summary>
	public ApiResponse<WorkflowHistoryEventResponse> GetWorkflowHistoryEventResponse { get; set; } = NotFound<WorkflowHistoryEventResponse>();

	/// <summary>Gets the events <see cref="GetWorkflowHistoryEventAsync"/> returns, keyed by sequence number.</summary>
	public Dictionary<long, WorkflowHistoryEventResponse> HistoryEvents { get; } = [];

	/// <summary>Gets whether the most recent <see cref="GetWorkflowHistoryPageAsync"/> call asked for a summary.</summary>
	public bool? LastHistoryPageSummary { get; private set; }

	/// <summary>
	/// Gets or sets what answers a read of part of a history, given where it starts and whether it asks for a summary;
	/// <see cref="GetWorkflowHistoryPageResponse"/> answers while this is not set.
	/// </summary>
	public Func<long?, bool?, ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>>>? HistoryPage { get; set; }

	/// <summary>Gets where each <see cref="GetWorkflowHistoryPageAsync"/> call started, its size and whether it asked for a summary.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<(long? AfterSequence, int? PageSize, bool? Summary)> HistoryPageReads { get; } = [];

	/// <summary>Gets or sets the response <see cref="GetWorkflowTrendAsync"/> returns.</summary>
	public ApiResponse<WorkflowTrendResponse> GetWorkflowTrendResponse { get; set; } = Ok(new WorkflowTrendResponse { Buckets = [] });

	/// <summary>Gets or sets the response <see cref="StartWorkflowAsync"/> returns.</summary>
	public ApiResponse<StartWorkflowResponse> StartWorkflowResponse { get; set; } = Ok(new StartWorkflowResponse { InstanceId = "generated" });

	/// <summary>Gets or sets the response <see cref="TerminateWorkflowAsync"/>, <see cref="SuspendWorkflowAsync"/>, <see cref="ResumeWorkflowAsync"/>, <see cref="RewindWorkflowAsync"/> and <see cref="RaiseWorkflowEventAsync"/> return.</summary>
	public ApiResponse<string> ControlResponse { get; set; } = Ok("accepted");

	/// <summary>Gets or sets a task the control calls of <see cref="ControlResponse"/> return instead of it, to hold one in flight.</summary>
	public Task<ApiResponse<string>>? ControlPending { get; set; }

	/// <summary>Gets or sets the response <see cref="PurgeWorkflowAsync"/> returns.</summary>
	public ApiResponse<PurgeResponse> PurgeWorkflowResponse { get; set; } = Ok(new PurgeResponse { DeletedInstanceCount = 0 });

	/// <summary>Gets or sets the response <see cref="PurgeWorkflowsAsync"/> returns.</summary>
	public ApiResponse<PurgeResponse> PurgeWorkflowsResponse { get; set; } = Ok(new PurgeResponse { DeletedInstanceCount = 0 });

	/// <summary>Gets the most recent <see cref="PurgeWorkflowsAsync"/> call's request, or <see langword="null"/> before the first call.</summary>
	public PurgeWorkflowsRequest? LastPurgeWorkflowsRequest { get; private set; }

	/// <summary>Gets or sets the response <see cref="ListEntitiesAsync"/> returns.</summary>
	public ApiResponse<EntityPageResponse> ListEntitiesResponse { get; set; } = Ok(new EntityPageResponse { Entities = [] });

	/// <summary>Gets or sets the response <see cref="GetEntityAsync"/> returns.</summary>
	public ApiResponse<EntityResponse> GetEntityResponse { get; set; } = NotFound<EntityResponse>();

	/// <summary>Gets or sets the response <see cref="GetEntityBacklogAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<EntityBacklogMessageResponse>> GetEntityBacklogResponse { get; set; } = Ok<IReadOnlyList<EntityBacklogMessageResponse>>([]);

	/// <summary>Gets or sets the response <see cref="ListEntitiesForCleanupAsync"/> returns.</summary>
	public ApiResponse<EntityCleanupResponse> ListEntitiesForCleanupResponse { get; set; } = Ok(new EntityCleanupResponse { InstanceIdsWithOrphanedLocks = [], EmptyEntityInstanceIds = [] });

	/// <summary>Gets or sets the response <see cref="ApplyEntityCleanupAsync"/> returns.</summary>
	public ApiResponse<EntityCleanupApplyResponse> ApplyEntityCleanupResponse { get; set; } = Ok(new EntityCleanupApplyResponse { DeletedInstanceIds = [] });

	/// <summary>Gets the last apply-cleanup request this client was given, so a test can assert on what the page built.</summary>
	public EntityCleanupApplyRequest? LastApplyEntityCleanupRequest { get; private set; }

	/// <summary>Gets or sets the response <see cref="TerminateWorkflowsAsync"/>, <see cref="SuspendWorkflowsAsync"/> and <see cref="ResumeWorkflowsAsync"/> return.</summary>
	public ApiResponse<BulkControlResponse> BulkControlResponse { get; set; } = Ok(new BulkControlResponse { Results = [] });

	/// <summary>Gets the most recent bulk control request, or <see langword="null"/> before the first call.</summary>
	public BulkControlRequest? LastBulkControlRequest { get; private set; }

	/// <summary>Gets or sets the response <see cref="RestartWorkflowAsync"/> returns.</summary>
	public ApiResponse<StartWorkflowResponse> RestartWorkflowResponse { get; set; } = Ok(new StartWorkflowResponse { InstanceId = "restarted" });

	/// <summary>Gets the most recent <see cref="RestartWorkflowAsync"/> call's request, or <see langword="null"/> before the first call.</summary>
	public RestartWorkflowRequest? LastRestartWorkflowRequest { get; private set; }

	/// <summary>Gets the most recent <see cref="SignalEntityAsync"/> call's request, or <see langword="null"/> before the first call.</summary>
	public SignalEntityRequest? LastSignalEntityRequest { get; private set; }

	/// <summary>Gets or sets the response <see cref="PreviewRerunWorkflowAsync"/> returns.</summary>
	public ApiResponse<RerunPreviewResponse> PreviewRerunWorkflowResponse { get; set; } = Ok(new RerunPreviewResponse { TasksToRun = [], EventsToDeliver = [], LocksToRelease = [], TimersToSet = [] });

	/// <summary>Gets the most recent <see cref="RerunWorkflowAsync"/> call's request, or <see langword="null"/> before the first call.</summary>
	public RerunWorkflowRequest? LastRerunWorkflowRequest { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<RerunPreviewResponse>> PreviewRerunWorkflowAsync(string taskHub, string instanceId, string expectedExecutionId, long sequenceNumber, CancellationToken cancellationToken = default)
	{
		Calls.Add($"rerun-preview:{taskHub}:{instanceId}:{expectedExecutionId}:{sequenceNumber.ToString(CultureInfo.InvariantCulture)}");
		return Task.FromResult(PreviewRerunWorkflowResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> RerunWorkflowAsync(string taskHub, string instanceId, RerunWorkflowRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"rerun:{taskHub}:{instanceId}");
		LastRerunWorkflowRequest = request;
		return ControlPending ?? Task.FromResult(ControlResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<BulkControlResponse>> TerminateWorkflowsAsync(string taskHub, BulkControlRequest request, CancellationToken cancellationToken = default)
		=> RecordBulk("terminate-many", taskHub, request);

	/// <inheritdoc/>
	public Task<ApiResponse<BulkControlResponse>> SuspendWorkflowsAsync(string taskHub, BulkControlRequest request, CancellationToken cancellationToken = default)
		=> RecordBulk("suspend-many", taskHub, request);

	/// <inheritdoc/>
	public Task<ApiResponse<BulkControlResponse>> ResumeWorkflowsAsync(string taskHub, BulkControlRequest request, CancellationToken cancellationToken = default)
		=> RecordBulk("resume-many", taskHub, request);

	/// <summary>Gets or sets an answer <see cref="RestartWorkflowAsync"/> waits for instead of <see cref="RestartWorkflowResponse"/>.</summary>
	public Task<ApiResponse<StartWorkflowResponse>>? RestartWorkflowPending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<StartWorkflowResponse>> RestartWorkflowAsync(string taskHub, string instanceId, RestartWorkflowRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"restart:{taskHub}:{instanceId}");
		LastRestartWorkflowRequest = request;
		return RestartWorkflowPending ?? Task.FromResult(RestartWorkflowResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> SignalEntityAsync(string taskHub, string entityName, string entityKey, SignalEntityRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"signal:{taskHub}:{entityName}:{entityKey}:{request.Operation}");
		LastSignalEntityRequest = request;
		return Task.FromResult(ControlResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<StartWorkflowResponse>> CallEntityAsync(string taskHub, string entityName, string entityKey, CallEntityRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"call:{taskHub}:{entityName}:{entityKey}:{request.Operation}");
		LastCallEntityRequest = request;
		return Task.FromResult(CallEntityResponse);
	}

	/// <summary>Gets the most recent <see cref="CallEntityAsync"/> call's request, or <see langword="null"/> before the first call.</summary>
	public CallEntityRequest? LastCallEntityRequest { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkerResponse>>> ListWorkersAsync(string taskHub, CancellationToken cancellationToken = default)
	{
		Calls.Add($"workers:{taskHub}");
		return Task.FromResult(ListWorkersResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<DefinitionResponse>>> ListDefinitionsAsync(string taskHub, CancellationToken cancellationToken = default)
	{
		Calls.Add($"definitions:{taskHub}");
		return Task.FromResult(ListDefinitionsResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<HubListResponse>> ListHubsAsync(CancellationToken cancellationToken = default)
	{
		Calls.Add("hubs");
		return ListHubsPending ?? Task.FromResult(ListHubsResponse);
	}

	/// <summary>Gets or sets an answer <see cref="GetEntrypointAsync"/> waits for instead of <see cref="GetEntrypointResponse"/>, which holds every permission lookup.</summary>
	public Task<ApiResponse<EntrypointResponse>>? GetEntrypointPending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<EntrypointResponse>> GetEntrypointAsync(string taskHub, CancellationToken cancellationToken = default)
	{
		Calls.Add($"entrypoint:{taskHub}");
		return GetEntrypointPending ?? Task.FromResult(GetEntrypointResponse);
	}

	/// <summary>Gets the parameters the most recent <see cref="ListWorkflowsAsync"/> call was given, or <see langword="null"/> before the first call.</summary>
	public (string? NamePrefix, string[]? RuntimeStatus, string[]? Tag, string? ContinuationToken)? LastListWorkflowsCall { get; private set; }

	/// <summary>Gets the further filters of the most recent <see cref="ListWorkflowsAsync"/> call, or <see langword="null"/> before the first call.</summary>
	public (string? InstanceIdPrefix, DateTimeOffset? CreatedTimeFrom, DateTimeOffset? CreatedTimeTo, DateTimeOffset? CompletedTimeFrom, string? Sort, int? PageSize, bool? IncludeTotal)? LastListWorkflowsFilter { get; private set; }

	/// <summary>Gets the latest completion time of the most recent <see cref="ListWorkflowsAsync"/> call.</summary>
	public DateTimeOffset? LastCompletedTimeTo { get; private set; }

	/// <summary>Gets whether the most recent <see cref="ListWorkflowsAsync"/> call asked for hidden instances.</summary>
	public bool? LastListWorkflowsIncludeHidden { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowPageResponse>> ListWorkflowsAsync(
		string taskHub,
		string? namePrefix = null,
		string? instanceIdPrefix = null,
		string[]? runtimeStatus = null,
		string[]? tag = null,
		DateTimeOffset? createdTimeFrom = null,
		DateTimeOffset? createdTimeTo = null,
		int? pageSize = null,
		string? continuationToken = null,
		bool? includeTotal = null,
		bool? includeEntities = null,
		DateTimeOffset? completedTimeFrom = null,
		DateTimeOffset? completedTimeTo = null,
		string? sort = null,
		bool? includeHidden = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"list:{taskHub}");
		LastListWorkflowsCall = (namePrefix, runtimeStatus, tag, continuationToken);
		LastListWorkflowsFilter = (instanceIdPrefix, createdTimeFrom, createdTimeTo, completedTimeFrom, sort, pageSize, includeTotal);
		LastCompletedTimeTo = completedTimeTo;
		LastListWorkflowsIncludeHidden = includeHidden;
		return Task.FromResult(ListWorkflowsResponse);
	}

	/// <summary>Gets whether the most recent <see cref="CountWorkflowsAsync"/> call asked for hidden instances.</summary>
	public bool? LastCountWorkflowsIncludeHidden { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowCountsResponse>> CountWorkflowsAsync(
		string taskHub,
		string? namePrefix = null,
		string? instanceIdPrefix = null,
		string[]? runtimeStatus = null,
		string[]? tag = null,
		DateTimeOffset? createdTimeFrom = null,
		DateTimeOffset? createdTimeTo = null,
		bool? includeEntities = null,
		DateTimeOffset? completedTimeFrom = null,
		DateTimeOffset? completedTimeTo = null,
		bool? includeHidden = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"counts:{taskHub}");
		LastCountWorkflowsIncludeHidden = includeHidden;
		return Task.FromResult(CountWorkflowsResponse);
	}

	/// <summary>Gets or sets an answer <see cref="GetWorkflowAsync"/> waits for instead of <see cref="GetWorkflowResponse"/>.</summary>
	public Task<ApiResponse<WorkflowInstanceResponse>>? GetWorkflowPending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowInstanceResponse>> GetWorkflowAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
	{
		Calls.Add($"get:{taskHub}:{instanceId}");
		return GetWorkflowPending ?? Task.FromResult(GetWorkflowResponse);
	}

	/// <summary>Gets or sets an answer <see cref="ListWorkflowExecutionsAsync"/> waits for instead of <see cref="ListWorkflowExecutionsResponse"/>.</summary>
	public Task<ApiResponse<IReadOnlyList<WorkflowInstanceResponse>>>? ListWorkflowExecutionsPending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowInstanceResponse>>> ListWorkflowExecutionsAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
	{
		Calls.Add($"executions:{taskHub}:{instanceId}");
		return ListWorkflowExecutionsPending ?? Task.FromResult(ListWorkflowExecutionsResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>>> GetWorkflowHistoryAsync(
		string taskHub,
		string instanceId,
		string executionId,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"history:{taskHub}:{instanceId}:{executionId}");
		return Task.FromResult(GetWorkflowHistoryResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>>> GetWorkflowHistoryPageAsync(
		string taskHub,
		string instanceId,
		string executionId,
		long? afterSequence = null,
		int? pageSize = null,
		bool? summary = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"history-page:{taskHub}:{instanceId}:{executionId}");
		LastHistoryPageSummary = summary;
		HistoryPageReads.Add((afterSequence, pageSize, summary));
		return Task.FromResult(HistoryPage?.Invoke(afterSequence, summary) ?? GetWorkflowHistoryPageResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowHistoryEventResponse>> GetWorkflowHistoryEventAsync(
		string taskHub,
		string instanceId,
		string executionId,
		long sequenceNumber,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"history-event:{taskHub}:{instanceId}:{executionId}:{sequenceNumber.ToString(CultureInfo.InvariantCulture)}");
		return Task.FromResult(HistoryEvents.TryGetValue(sequenceNumber, out WorkflowHistoryEventResponse? found) ? Ok(found) : GetWorkflowHistoryEventResponse);
	}

	/// <summary>Gets or sets the response <see cref="GetWorkflowPendingAsync"/> returns.</summary>
	public ApiResponse<WorkflowPendingResponse> GetWorkflowPendingResponse { get; set; } = Ok(new WorkflowPendingResponse { Timers = [] });

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowPendingResponse>> GetWorkflowPendingAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
	{
		Calls.Add($"pending:{taskHub}:{instanceId}");
		return Task.FromResult(GetWorkflowPendingResponse);
	}

	/// <summary>Gets or sets the response <see cref="GetWorkflowPendingStepsAsync"/> returns.</summary>
	public ApiResponse<WorkflowPendingStepsResponse> GetWorkflowPendingStepsResponse { get; set; } = Ok(new WorkflowPendingStepsResponse { Steps = [] });

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowPendingStepsResponse>> GetWorkflowPendingStepsAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
	{
		Calls.Add($"pending-steps:{taskHub}:{instanceId}");
		return Task.FromResult(GetWorkflowPendingStepsResponse);
	}

	/// <summary>Gets or sets the response <see cref="GetWorkflowLogsAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>> GetWorkflowLogsResponse { get; set; } = Ok<IReadOnlyList<WorkflowLogEntryResponse>>([]);

	/// <summary>Gets or sets what answers <see cref="GetWorkflowLogsAsync"/> by the sequence number asked after, in place of <see cref="GetWorkflowLogsResponse"/>.</summary>
	public Func<long?, ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>>>? GetWorkflowLogsByCursor { get; set; }

	/// <summary>Gets what each <see cref="GetWorkflowLogsAsync"/> call asked for, in order.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<(string ExecutionId, long? AfterSequence, int? TaskId, string? Level)> LogReads { get; } = [];

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>>> GetWorkflowLogsAsync(
		string taskHub,
		string instanceId,
		string executionId,
		long? afterSequence = null,
		int? taskId = null,
		string? level = null,
		int? pageSize = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"logs:{taskHub}:{instanceId}:{executionId}");
		LogReads.Add((executionId, afterSequence, taskId, level));
		return Task.FromResult(GetWorkflowLogsByCursor?.Invoke(afterSequence) ?? GetWorkflowLogsResponse);
	}

	/// <summary>Gets whether the most recent <see cref="GetWorkflowTrendAsync"/> call asked for hidden instances.</summary>
	public bool? LastTrendIncludeHidden { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowTrendResponse>> GetWorkflowTrendAsync(
		string taskHub,
		DateTimeOffset timeFrom,
		DateTimeOffset timeTo,
		TimeSpan bucket,
		string? namePrefix = null,
		string[]? tag = null,
		bool? includeHidden = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"trend:{taskHub}");
		LastTrendIncludeHidden = includeHidden;
		LastTrendCall = (timeFrom, timeTo, bucket);
		return Task.FromResult(GetWorkflowTrendResponse);
	}

	/// <summary>Gets or sets the response <see cref="ListWorkflowRunsAsync"/> returns.</summary>
	public ApiResponse<WorkflowRunsResponse> ListWorkflowRunsResponse { get; set; } = Ok(new WorkflowRunsResponse { Name = "Order", Runs = [] });

	/// <summary>Gets or sets an answer <see cref="ListWorkflowRunsAsync"/> waits for instead of <see cref="ListWorkflowRunsResponse"/>.</summary>
	public Task<ApiResponse<WorkflowRunsResponse>>? ListWorkflowRunsPending { get; set; }

	/// <summary>Gets whether the most recent <see cref="ListWorkflowRunsAsync"/> call asked for hidden instances.</summary>
	public bool? LastRunsIncludeHidden { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowRunsResponse>> ListWorkflowRunsAsync(string taskHub, string name, int? limit = null, bool? includeHidden = null, CancellationToken cancellationToken = default)
	{
		Calls.Add($"runs:{taskHub}:{name}:{limit?.ToString(CultureInfo.InvariantCulture)}");
		LastRunsIncludeHidden = includeHidden;
		return ListWorkflowRunsPending ?? Task.FromResult(ListWorkflowRunsResponse);
	}

	/// <summary>Gets the pages <see cref="ListChildWorkflowsAsync"/> returns, keyed by parent instance id and token (empty for the first page).</summary>
	public Dictionary<(string InstanceId, string Token), ApiResponse<WorkflowPageResponse>> ChildPages { get; } = [];

	/// <summary>Gets or sets a task <see cref="ListChildWorkflowsAsync"/> returns instead, so that a test decides when it answers.</summary>
	public Task<ApiResponse<WorkflowPageResponse>>? ChildPagePending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowPageResponse>> ListChildWorkflowsAsync(
		string taskHub,
		string instanceId,
		string? executionId = null,
		int? pageSize = null,
		string? continuationToken = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"children:{taskHub}:{instanceId}:{executionId}:{continuationToken}");
		if (ChildPagePending is { } pending)
		{
			return pending;
		}

		return Task.FromResult(ChildPages.GetValueOrDefault((instanceId, continuationToken ?? string.Empty)) ?? Ok(new WorkflowPageResponse { Instances = [] }));
	}

	/// <summary>
	/// Gets or sets what opens an events stream: by default a <c>501</c>, as for a deployment that has no live updates. A
	/// test hands out a <c>ScriptedEventStream</c> here to write the stream by hand.
	/// </summary>
	public Func<HttpResponseMessage> EventsResponse { get; set; } = static () => new HttpResponseMessage(HttpStatusCode.NotImplemented);

	/// <summary>Gets how many events streams were opened. Safe to read while the live service opens them from its own thread.</summary>
	public int EventStreamsOpened => Volatile.Read(ref _eventStreamsOpened);

	/// <inheritdoc/>
	public Task<HttpResponseMessage> OpenWorkflowEventsAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _eventStreamsOpened);
		return Task.FromResult(EventsResponse());
	}

	/// <summary>Gets the range and interval of the most recent <see cref="GetWorkflowTrendAsync"/> call, or <see langword="null"/> before the first one.</summary>
	public (DateTimeOffset From, DateTimeOffset To, TimeSpan Bucket)? LastTrendCall { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<StartWorkflowResponse>> StartWorkflowAsync(string taskHub, StartWorkflowRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"start:{taskHub}:{request.Name}");
		LastStartWorkflowRequest = request;
		return Task.FromResult(StartWorkflowResponse);
	}

	/// <summary>Gets the most recent <see cref="StartWorkflowAsync"/> call's request, or <see langword="null"/> before the first call.</summary>
	public StartWorkflowRequest? LastStartWorkflowRequest { get; private set; }

	/// <summary>Gets the most recent Terminate/Suspend/Resume/Rewind call's request, or <see langword="null"/> before the first call.</summary>
	public ControlRequest? LastControlRequest { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<string>> TerminateWorkflowAsync(string taskHub, string instanceId, ControlRequest request, CancellationToken cancellationToken = default)
		=> Record("terminate", taskHub, instanceId, request);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> SuspendWorkflowAsync(string taskHub, string instanceId, ControlRequest request, CancellationToken cancellationToken = default)
		=> Record("suspend", taskHub, instanceId, request);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> ResumeWorkflowAsync(string taskHub, string instanceId, ControlRequest request, CancellationToken cancellationToken = default)
		=> Record("resume", taskHub, instanceId, request);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> RewindWorkflowAsync(string taskHub, string instanceId, ControlRequest request, CancellationToken cancellationToken = default)
		=> Record("rewind", taskHub, instanceId, request);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> RaiseWorkflowEventAsync(string taskHub, string instanceId, string eventName, JsonElement? input, CancellationToken cancellationToken = default)
		=> Record($"raise:{eventName}", taskHub, instanceId);

	/// <summary>Gets or sets an answer <see cref="PurgeWorkflowAsync"/> waits for instead of <see cref="PurgeWorkflowResponse"/>.</summary>
	public Task<ApiResponse<PurgeResponse>>? PurgeWorkflowPending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<PurgeResponse>> PurgeWorkflowAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
	{
		Calls.Add($"purge:{taskHub}:{instanceId}");
		return PurgeWorkflowPending ?? Task.FromResult(PurgeWorkflowResponse);
	}

	/// <summary>Gets or sets an answer <see cref="PurgeWorkflowsAsync"/> waits for instead of <see cref="PurgeWorkflowsResponse"/>.</summary>
	public Task<ApiResponse<PurgeResponse>>? PurgeWorkflowsPending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<PurgeResponse>> PurgeWorkflowsAsync(string taskHub, PurgeWorkflowsRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"purge-many:{taskHub}");
		LastPurgeWorkflowsRequest = request;
		return PurgeWorkflowsPending ?? Task.FromResult(PurgeWorkflowsResponse);
	}

	/// <summary>Gets the parameters the most recent <see cref="ListEntitiesAsync"/> call was given, or <see langword="null"/> before the first call.</summary>
	public (string? InstanceIdStartsWith, bool? LockedOnly, string? ContinuationToken)? LastListEntitiesCall { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<EntityPageResponse>> ListEntitiesAsync(
		string taskHub,
		string? instanceIdStartsWith = null,
		bool? includeState = null,
		int? pageSize = null,
		string? continuationToken = null,
		bool? lockedOnly = null,
		bool? includeTotal = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"entities:{taskHub}");
		LastListEntitiesCall = (instanceIdStartsWith, lockedOnly, continuationToken);
		LastListEntitiesIncludeTotal = includeTotal;
		return Task.FromResult(ListEntitiesResponse);
	}

	/// <summary>Gets whether the most recent <see cref="ListEntitiesAsync"/> call asked for a total.</summary>
	public bool? LastListEntitiesIncludeTotal { get; private set; }

	/// <summary>Gets or sets an answer <see cref="GetEntityAsync"/> waits for instead of <see cref="GetEntityResponse"/>.</summary>
	public Task<ApiResponse<EntityResponse>>? GetEntityPending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<EntityResponse>> GetEntityAsync(
		string taskHub,
		string entityName,
		string entityKey,
		bool? includeState = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"entity:{taskHub}:{entityName}:{entityKey}");
		return GetEntityPending ?? Task.FromResult(GetEntityResponse);
	}

	/// <summary>Gets or sets an answer <see cref="GetEntityBacklogAsync"/> waits for instead of <see cref="GetEntityBacklogResponse"/>.</summary>
	public Task<ApiResponse<IReadOnlyList<EntityBacklogMessageResponse>>>? GetEntityBacklogPending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<EntityBacklogMessageResponse>>> GetEntityBacklogAsync(
		string taskHub,
		string entityName,
		string entityKey,
		int? limit = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"entity-backlog:{taskHub}:{entityName}:{entityKey}");
		return GetEntityBacklogPending ?? Task.FromResult(GetEntityBacklogResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<EntityCleanupResponse>> ListEntitiesForCleanupAsync(string taskHub, EntityCleanupRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"cleanup:{taskHub}");
		return Task.FromResult(ListEntitiesForCleanupResponse);
	}

	/// <summary>Gets or sets an answer <see cref="ApplyEntityCleanupAsync"/> waits for instead of <see cref="ApplyEntityCleanupResponse"/>.</summary>
	public Task<ApiResponse<EntityCleanupApplyResponse>>? ApplyEntityCleanupPending { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<EntityCleanupApplyResponse>> ApplyEntityCleanupAsync(string taskHub, EntityCleanupApplyRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		LastApplyEntityCleanupRequest = request;
		Calls.Add($"cleanup-apply:{taskHub}");
		return ApplyEntityCleanupPending ?? Task.FromResult(ApplyEntityCleanupResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> ForceReleaseEntityLockAsync(string taskHub, string entityName, string entityKey, ControlRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"forceReleaseLock:{taskHub}:{entityName}:{entityKey}");
		return ControlPending ?? Task.FromResult(ControlResponse);
	}

	/// <summary>Builds a successful response wrapping <paramref name="content"/>.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>, which callers dispose.")]
	public static ApiResponse<T> Ok<T>(T content) => new(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = new HttpRequestMessage() }, content, new RefitSettings());

	/// <summary>Builds a response with a status and no content.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>, which callers dispose.")]
	public static ApiResponse<T> Status<T>(HttpStatusCode status) => new(new HttpResponseMessage(status) { RequestMessage = new HttpRequestMessage() }, default!, new RefitSettings());

	/// <summary>Builds a 404 response with no content, matching what the real API returns for an unknown instance.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>, which callers dispose.")]
	public static ApiResponse<T> NotFound<T>() => new(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = new HttpRequestMessage() }, default!, new RefitSettings());

	/// <summary>Builds a response with a failure status and no content.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>, which callers dispose.")]
	public static ApiResponse<T> Failed<T>(HttpStatusCode status) => new(new HttpResponseMessage(status) { RequestMessage = new HttpRequestMessage() }, default!, new RefitSettings());

	/// <summary>Gets or sets an answer the bulk control calls wait for instead of <see cref="BulkControlResponse"/>.</summary>
	public Task<ApiResponse<BulkControlResponse>>? BulkControlPending { get; set; }

	private Task<ApiResponse<BulkControlResponse>> RecordBulk(string operation, string taskHub, BulkControlRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"{operation}:{taskHub}:{string.Join(',', request.InstanceIds)}");
		LastBulkControlRequest = request;
		return BulkControlPending ?? Task.FromResult(BulkControlResponse);
	}

	private Task<ApiResponse<string>> Record(string operation, string taskHub, string instanceId, ControlRequest? request = null)
	{
		Calls.Add($"{operation}:{taskHub}:{instanceId}");
		if (request is not null)
		{
			LastControlRequest = request;
		}

		return ControlPending ?? Task.FromResult(ControlResponse);
	}
}
