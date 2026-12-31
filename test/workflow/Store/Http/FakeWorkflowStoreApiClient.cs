// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// A scriptable fake <see cref="IWorkflowStoreApiClient"/>: every member returns whichever response field the test
/// set beforehand, so <see cref="HttpWorkflowStore"/>'s HTTP-status-to-exception translation can be proven without a
/// live server. Only the members this project's tests actually drive are meaningfully implemented; the rest throw,
/// since a test that reaches one signals a gap in this fake rather than in <see cref="HttpWorkflowStore"/>.
/// </summary>
internal sealed class FakeWorkflowStoreApiClient : IWorkflowStoreApiClient
{
	/// <summary>The response every <c>Task&lt;ApiResponse&lt;string&gt;&gt;</c>-returning member returns.</summary>
	public ApiResponse<string>? StringResponse { get; set; }

	/// <summary>The response <see cref="CheckpointWorkflowAsync"/> returns.</summary>
	public ApiResponse<string>? CheckpointResponse { get; set; }

	/// <summary>The response <see cref="CheckpointWorkflowWithApprovalsAsync"/> returns.</summary>
	public ApiResponse<string>? ApprovalCheckpointResponse { get; set; }

	/// <summary>The response <see cref="SendRerunMessagesAsync"/> returns.</summary>
	public ApiResponse<string>? RerunSendResponse { get; set; }

	/// <summary>The response <see cref="CreateWorkflowAsync"/> returns.</summary>
	public ApiResponse<string>? CreateWorkflowResponse { get; set; }

	/// <summary>The response <see cref="QueryAsync"/> returns.</summary>
	public ApiResponse<WorkflowQueryResult>? QueryResponse { get; set; }

	/// <summary>The response <see cref="GetStepQueueAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<WorkflowStepQueueEntry>>? StepQueueResponse { get; set; }

	/// <summary>How often <see cref="AppendLogsAsync"/> was reached.</summary>
	public int LogAppendCount { get; private set; }

	/// <summary>The response <see cref="HeartbeatWorkerAsync"/> returns.</summary>
	public ApiResponse<WorkerHeartbeatResponse>? HeartbeatResponse { get; set; }

	/// <summary>The response <see cref="ListWorkersAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<WorkflowWorkerInfo>>? WorkerListResponse { get; set; }

	/// <summary>The response <see cref="ListConnectorsAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<WorkflowConnectorVersion>>? ConnectorListResponse { get; set; }

	/// <summary>The response <see cref="GetConnectorAsync"/> returns.</summary>
	public ApiResponse<WorkflowConnectorVersion>? ConnectorResponse { get; set; }

	/// <summary>What both connector reads throw instead of answering, as a transport that fails does.</summary>
	public Exception? ConnectorFailure { get; set; }

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowConnectorVersion>>> ListConnectorsAsync(string taskHub, CancellationToken cancellationToken = default)
		=> ConnectorFailure is null ? Task.FromResult(ConnectorListResponse!) : Task.FromException<ApiResponse<IReadOnlyList<WorkflowConnectorVersion>>>(ConnectorFailure);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowConnectorVersion>> GetConnectorAsync(string taskHub, string name, int version, string? knownSha256 = null, CancellationToken cancellationToken = default)
		=> ConnectorFailure is null ? Task.FromResult(ConnectorResponse!) : Task.FromException<ApiResponse<WorkflowConnectorVersion>>(ConnectorFailure);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowClaim>> ClaimWorkflowAsync(string taskHub, ClaimWorkflowRequest request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<StepClaim>> ClaimStepAsync(string taskHub, ClaimStepRequest request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<RenewLockResponse>> RenewWorkflowLockAsync(string taskHub, WorkflowLockRequest request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<RenewLockResponse>> RenewStepLockAsync(string taskHub, StepLockRequest request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> AbandonWorkflowAsync(string taskHub, WorkflowLockRequest request, CancellationToken cancellationToken = default)
		=> Task.FromResult(StringResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> AbandonStepAsync(string taskHub, StepLockRequest request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> ReleaseWorkflowAsync(string taskHub, WorkflowLockRequest request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> CheckpointWorkflowAsync(string taskHub, WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
		=> Task.FromResult(CheckpointResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> CheckpointWorkflowWithApprovalsAsync(string taskHub, WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
		=> Task.FromResult(ApprovalCheckpointResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> CheckpointWorkflowWithLimitsAsync(string taskHub, WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> SendLimitMessagesAsync(string taskHub, IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowApproval>> GetApprovalAsync(string taskHub, string approvalId, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowApprovalQueryResult>> QueryApprovalsAsync(string taskHub, WorkflowApprovalQuery query, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<ResolveApprovalResponse>> ResolveApprovalAsync(string taskHub, WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowApprovalNoticeClaim>> ClaimApprovalNoticeAsync(string taskHub, ClaimApprovalNoticeRequest request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> AcknowledgeApprovalNoticeAsync(string taskHub, ApprovalNoticeLockRequest request, CancellationToken cancellationToken = default)
		=> Task.FromResult(StringResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> AbandonApprovalNoticeAsync(string taskHub, ApprovalNoticeLockRequest request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> CompleteStepAsync(string taskHub, StepCompletion completion, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> CreateWorkflowAsync(string taskHub, CreateWorkflowRequest request, CancellationToken cancellationToken = default)
		=> Task.FromResult(CreateWorkflowResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> SendMessagesAsync(string taskHub, IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> SendRerunMessagesAsync(string taskHub, IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
		=> Task.FromResult(RerunSendResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowSnapshot>> GetWorkflowStateAsync(string taskHub, string instanceId, string? executionId, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowSnapshot>>> GetAllExecutionStatesAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowHistoryEnvelope>>> GetHistoryEventsAsync(string taskHub, string instanceId, string executionId, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowStepQueueEntry>>> GetStepQueueAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default)
		=> Task.FromResult(StepQueueResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> AppendLogsAsync(string taskHub, WorkflowLogAppendRequest request, CancellationToken cancellationToken = default)
	{
		LogAppendCount++;
		return Task.FromResult(StringResponse!);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowLogEntry>>> GetLogsAsync(string taskHub, WorkflowLogQuery query, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowQueryResult>> QueryAsync(string taskHub, WorkflowQuery query, CancellationToken cancellationToken = default)
		=> Task.FromResult(QueryResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowCountResult>> CountAsync(string taskHub, WorkflowQuery query, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowPurgeResult>> PurgeInstancesAsync(string taskHub, WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> RegisterWorkerAsync(string taskHub, WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
		=> Task.FromResult(StringResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkerHeartbeatResponse>> HeartbeatWorkerAsync(string taskHub, WorkerIdRequest request, CancellationToken cancellationToken = default)
		=> Task.FromResult(HeartbeatResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> RemoveWorkerAsync(string taskHub, WorkerIdRequest request, CancellationToken cancellationToken = default)
		=> Task.FromResult(StringResponse!);

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowWorkerInfo>>> ListWorkersAsync(string taskHub, CancellationToken cancellationToken = default)
		=> Task.FromResult(WorkerListResponse!);

	private readonly Lock _eventsLock = new();
	private readonly Queue<Func<CancellationToken, Task<HttpResponseMessage>>> _eventOpens = new();
	private readonly List<string?> _openedInstanceIds = [];

	/// <summary>Scripts what the next <see cref="OpenChangesAsync"/> does; the last script given answers every open after it.</summary>
	/// <param name="open">Answers the open, with the response, or an exception that stands for a lost connection.</param>
	public void ScriptEventsOpen(Func<CancellationToken, Task<HttpResponseMessage>> open)
	{
		ArgumentNullException.ThrowIfNull(open);

		lock (_eventsLock)
		{
			_eventOpens.Enqueue(open);
		}
	}

	/// <summary>Gets the instance id each <see cref="OpenChangesAsync"/> asked for, in order.</summary>
	public IReadOnlyList<string?> OpenedInstanceIds
	{
		get
		{
			lock (_eventsLock)
			{
				return [.. _openedInstanceIds];
			}
		}
	}

	/// <inheritdoc/>
	public Task<HttpResponseMessage> OpenChangesAsync(string taskHub, string? instanceId = null, CancellationToken cancellationToken = default)
	{
		Func<CancellationToken, Task<HttpResponseMessage>> open;
		lock (_eventsLock)
		{
			_openedInstanceIds.Add(instanceId);
			open = _eventOpens.Count > 1 ? _eventOpens.Dequeue() : _eventOpens.Peek();
		}

		return open(cancellationToken);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> CreateHubAsync(string taskHub, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<ApiResponse<string>> DeleteHubAsync(string taskHub, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
