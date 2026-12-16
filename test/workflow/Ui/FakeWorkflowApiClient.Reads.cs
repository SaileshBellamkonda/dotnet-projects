// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

public sealed partial class FakeWorkflowApiClient
{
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

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowPendingResponse>> GetWorkflowPendingAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
	{
		Calls.Add($"pending:{taskHub}:{instanceId}");
		return Task.FromResult(GetWorkflowPendingResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowPendingStepsResponse>> GetWorkflowPendingStepsAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
	{
		Calls.Add($"pending-steps:{taskHub}:{instanceId}");
		return Task.FromResult(GetWorkflowPendingStepsResponse);
	}

	/// <summary>Gets or sets what answers <see cref="GetWorkflowLogsAsync"/> by the sequence number asked after, in place of <see cref="GetWorkflowLogsResponse"/>.</summary>
	public Func<long?, ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>>>? GetWorkflowLogsByCursor { get; set; }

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
}
