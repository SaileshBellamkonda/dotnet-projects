// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The hand-written Refit interface covering the store plane's complete route surface (<c>/v1/api/{taskHub}/store/*</c>)
/// plus the two lifecycle routes on the admin plane (<c>/v1/api/{taskHub}/admin/*</c>) — everything
/// <see cref="HttpWorkflowStore"/> needs, on one client.
/// </summary>
/// <remarks>
/// <strong>Internal, unlike <c>Workflow.Api.Client</c>'s public <c>IWorkflowApiClient</c>.</strong> That client is
/// meant for direct consumption by arbitrary callers; this one exists purely to back <see cref="HttpWorkflowStore"/>
/// — nothing outside this project ever constructs a request against it directly.
/// <para>
/// SPI types (<see cref="WorkflowClaim"/>, <see cref="StepClaim"/>, <see cref="WorkflowStoreCheckpoint"/>,
/// <see cref="StepCompletion"/>, <see cref="CreateWorkflowRequest"/>, <see cref="WorkflowOutboundMessage"/>,
/// <see cref="WorkflowQuery"/>, <see cref="WorkflowQueryResult"/>, <see cref="WorkflowCountResult"/>,
/// <see cref="WorkflowPurgeFilter"/>, <see cref="WorkflowPurgeResult"/>, <see cref="WorkflowSnapshot"/>,
/// <see cref="WorkflowHistoryEnvelope"/>) travel on the wire directly — the server's own store-plane endpoints put
/// exactly these types on the wire, so there is no fidelity gap to bridge. Only the handful of routes that take
/// loose scalar parameters server-side get a small named request type from <see cref="ClaimWorkflowRequest"/> and
/// its siblings.
/// </para>
/// <para>
/// Every method returns <see cref="ApiResponse{T}"/> rather than the bare payload, so <see cref="HttpWorkflowStore"/>
/// can inspect the status code to translate a failure into the right <see cref="Exceptions.WorkflowStoreException"/>
/// subclass — a <c>409</c> means something different on <see cref="CreateWorkflowAsync"/> (already exists) than it
/// does on <see cref="CheckpointWorkflowAsync"/> (lease lost), so the translation is necessarily per-call, not a
/// single status-code table.
/// </para>
/// </remarks>
[Headers("Accept: application/json")]
internal interface IWorkflowStoreApiClient
{
	/// <summary>Claims the next available batch of workflow or entity messages, waiting up to the given timeout.</summary>
	[Post("/v1/api/{taskHub}/store/claim/workflow")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowClaim>> ClaimWorkflowAsync(string taskHub, [Body] ClaimWorkflowRequest request, CancellationToken cancellationToken = default);

	/// <summary>Claims the next available step message, waiting up to the given timeout.</summary>
	[Post("/v1/api/{taskHub}/store/claim/step")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<StepClaim>> ClaimStepAsync(string taskHub, [Body] ClaimStepRequest request, CancellationToken cancellationToken = default);

	/// <summary>Extends a claimed workflow instance's lease.</summary>
	[Post("/v1/api/{taskHub}/store/renew/workflow")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<RenewLockResponse>> RenewWorkflowLockAsync(string taskHub, [Body] WorkflowLockRequest request, CancellationToken cancellationToken = default);

	/// <summary>Extends a claimed step message's lease.</summary>
	[Post("/v1/api/{taskHub}/store/renew/step")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<RenewLockResponse>> RenewStepLockAsync(string taskHub, [Body] StepLockRequest request, CancellationToken cancellationToken = default);

	/// <summary>Gives up a claimed workflow instance so it becomes immediately claimable again.</summary>
	[Post("/v1/api/{taskHub}/store/abandon/workflow")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> AbandonWorkflowAsync(string taskHub, [Body] WorkflowLockRequest request, CancellationToken cancellationToken = default);

	/// <summary>Gives up a claimed step message so it becomes immediately claimable again.</summary>
	[Post("/v1/api/{taskHub}/store/abandon/step")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> AbandonStepAsync(string taskHub, [Body] StepLockRequest request, CancellationToken cancellationToken = default);

	/// <summary>Gives up a claimed workflow instance because the caller intentionally stopped processing it.</summary>
	[Post("/v1/api/{taskHub}/store/release/workflow")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> ReleaseWorkflowAsync(string taskHub, [Body] WorkflowLockRequest request, CancellationToken cancellationToken = default);

	/// <summary>Atomically applies everything one dispatched batch changed.</summary>
	[Post("/v1/api/{taskHub}/store/checkpoint")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> CheckpointWorkflowAsync(string taskHub, [Body] WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default);

	/// <summary>Like <see cref="CheckpointWorkflowAsync"/>, for a checkpoint with a step that has a limit, a priority or a fairness key.</summary>
	/// <remarks>
	/// A route of its own, so that a server predating step limits answers <c>404</c> and applies nothing instead of queuing
	/// the step unlimited. It applies approvals too.
	/// </remarks>
	[Post("/v1/api/{taskHub}/store/checkpoint/limits")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> CheckpointWorkflowWithLimitsAsync(string taskHub, [Body] WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default);

	/// <summary>Atomically records a step's response and consumes the claim that produced it.</summary>
	[Post("/v1/api/{taskHub}/store/complete-step")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> CompleteStepAsync(string taskHub, [Body] StepCompletion completion, CancellationToken cancellationToken = default);

	/// <summary>Atomically creates a workflow instance and enqueues the message that starts it.</summary>
	[Post("/v1/api/{taskHub}/store/create-workflow")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> CreateWorkflowAsync(string taskHub, [Body] CreateWorkflowRequest request, CancellationToken cancellationToken = default);

	/// <summary>Enqueues messages that are not tied to a claim.</summary>
	[Post("/v1/api/{taskHub}/store/send-messages")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SendMessagesAsync(string taskHub, [Body] IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default);

	/// <summary>Enqueues messages of which at least one asks a finished instance to run again — see <see cref="IWorkflowMessageTransport.CanReviveForRerun"/>.</summary>
	/// <remarks>
	/// A route of its own, so that a server predating running again answers <c>404</c> and queues nothing instead of
	/// queueing a message it would never deliver.
	/// </remarks>
	[Post("/v1/api/{taskHub}/store/send-messages/rerun")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SendRerunMessagesAsync(string taskHub, [Body] IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default);

	/// <summary>Enqueues messages of which at least one has a limit, a priority or a fairness key.</summary>
	/// <remarks>A route of its own, for the reason given on <see cref="CheckpointWorkflowWithLimitsAsync"/>.</remarks>
	[Post("/v1/api/{taskHub}/store/send-messages/limits")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SendLimitMessagesAsync(string taskHub, [Body] IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default);

	/// <summary>Reads one execution's current state.</summary>
	[Get("/v1/api/{taskHub}/store/state/{instanceId}")]
	Task<ApiResponse<WorkflowSnapshot>> GetWorkflowStateAsync(string taskHub, string instanceId, [Query] string? executionId, CancellationToken cancellationToken = default);

	/// <summary>Reads the state of every execution an instance has had.</summary>
	[Get("/v1/api/{taskHub}/store/state/{instanceId}/executions")]
	Task<ApiResponse<IReadOnlyList<WorkflowSnapshot>>> GetAllExecutionStatesAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Reads one execution's history, in order.</summary>
	[Get("/v1/api/{taskHub}/store/state/{instanceId}/executions/{executionId}/history")]
	Task<ApiResponse<IReadOnlyList<WorkflowHistoryEnvelope>>> GetHistoryEventsAsync(string taskHub, string instanceId, string executionId, CancellationToken cancellationToken = default);

	/// <summary>Reads the step messages queued for an instance — see <see cref="IWorkflowStepQueueStore.GetStepQueueAsync"/>.</summary>
	[Get("/v1/api/{taskHub}/store/state/{instanceId}/steps")]
	Task<ApiResponse<IReadOnlyList<WorkflowStepQueueEntry>>> GetStepQueueAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Appends entries to one execution's log — see <see cref="IWorkflowLogStore.AppendLogsAsync"/>.</summary>
	[Post("/v1/api/{taskHub}/store/logs")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> AppendLogsAsync(string taskHub, [Body] WorkflowLogAppendRequest request, CancellationToken cancellationToken = default);

	/// <summary>Reads part of one execution's log — see <see cref="IWorkflowLogStore.GetLogsAsync"/>.</summary>
	[Post("/v1/api/{taskHub}/store/logs/query")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<IReadOnlyList<WorkflowLogEntry>>> GetLogsAsync(string taskHub, [Body] WorkflowLogQuery query, CancellationToken cancellationToken = default);

	/// <summary>Queries instances with full predicate fidelity.</summary>
	[Post("/v1/api/{taskHub}/store/query")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowQueryResult>> QueryAsync(string taskHub, [Body] WorkflowQuery query, CancellationToken cancellationToken = default);

	/// <summary>Counts the workflows matching a filter, grouped by run status, with full predicate fidelity.</summary>
	[Post("/v1/api/{taskHub}/store/query/counts")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowCountResult>> CountAsync(string taskHub, [Body] WorkflowQuery query, CancellationToken cancellationToken = default);

	/// <summary>Permanently deletes the instances a filter selects, with full predicate fidelity.</summary>
	[Post("/v1/api/{taskHub}/store/purge")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowPurgeResult>> PurgeInstancesAsync(string taskHub, [Body] WorkflowPurgeFilter filter, CancellationToken cancellationToken = default);

	/// <summary>Applies a checkpoint that opens or closes approvals — see <see cref="IWorkflowStore.CheckpointWorkflowAsync"/>.</summary>
	/// <remarks>
	/// A route of its own, so that a server predating approvals answers <c>404</c> and applies nothing instead of
	/// applying the batch without them.
	/// </remarks>
	[Post("/v1/api/{taskHub}/store/checkpoint/approvals")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> CheckpointWorkflowWithApprovalsAsync(string taskHub, [Body] WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default);

	/// <summary>Reads one approval — see <see cref="IWorkflowApprovalStore.GetApprovalAsync"/>. <c>204</c> when there is none.</summary>
	[Get("/v1/api/{taskHub}/store/approvals/{approvalId}")]
	Task<ApiResponse<WorkflowApproval>> GetApprovalAsync(string taskHub, string approvalId, CancellationToken cancellationToken = default);

	/// <summary>Queries approvals — see <see cref="IWorkflowApprovalStore.QueryApprovalsAsync"/>.</summary>
	[Post("/v1/api/{taskHub}/store/approvals/query")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowApprovalQueryResult>> QueryApprovalsAsync(string taskHub, [Body] WorkflowApprovalQuery query, CancellationToken cancellationToken = default);

	/// <summary>Records a decision — see <see cref="IWorkflowApprovalStore.ResolveApprovalAsync"/>.</summary>
	[Post("/v1/api/{taskHub}/store/approvals/resolve")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<ResolveApprovalResponse>> ResolveApprovalAsync(string taskHub, [Body] WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken = default);

	/// <summary>Leases a waiting approval notice — see <see cref="IWorkflowApprovalStore.TryClaimApprovalNoticeAsync"/>. <c>204</c> when none arrived in time.</summary>
	[Post("/v1/api/{taskHub}/store/approvals/notices/claim")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowApprovalNoticeClaim>> ClaimApprovalNoticeAsync(string taskHub, [Body] ClaimApprovalNoticeRequest request, CancellationToken cancellationToken = default);

	/// <summary>Removes a delivered approval notice — see <see cref="IWorkflowApprovalStore.AcknowledgeApprovalNoticeAsync"/>.</summary>
	[Post("/v1/api/{taskHub}/store/approvals/notices/acknowledge")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> AcknowledgeApprovalNoticeAsync(string taskHub, [Body] ApprovalNoticeLockRequest request, CancellationToken cancellationToken = default);

	/// <summary>Gives up a claimed approval notice — see <see cref="IWorkflowApprovalStore.AbandonApprovalNoticeAsync"/>.</summary>
	[Post("/v1/api/{taskHub}/store/approvals/notices/abandon")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> AbandonApprovalNoticeAsync(string taskHub, [Body] ApprovalNoticeLockRequest request, CancellationToken cancellationToken = default);

	/// <summary>Records a worker — see <see cref="IWorkflowWorkerRegistry.RegisterWorkerAsync"/>.</summary>
	[Post("/v1/api/{taskHub}/store/workers/register")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> RegisterWorkerAsync(string taskHub, [Body] WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default);

	/// <summary>Records that a worker is still there — see <see cref="IWorkflowWorkerRegistry.HeartbeatWorkerAsync"/>.</summary>
	[Post("/v1/api/{taskHub}/store/workers/heartbeat")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkerHeartbeatResponse>> HeartbeatWorkerAsync(string taskHub, [Body] WorkerIdRequest request, CancellationToken cancellationToken = default);

	/// <summary>Forgets a worker — see <see cref="IWorkflowWorkerRegistry.RemoveWorkerAsync"/>.</summary>
	[Post("/v1/api/{taskHub}/store/workers/remove")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> RemoveWorkerAsync(string taskHub, [Body] WorkerIdRequest request, CancellationToken cancellationToken = default);

	/// <summary>Lists the workers — see <see cref="IWorkflowWorkerRegistry.ListWorkersAsync"/>.</summary>
	[Get("/v1/api/{taskHub}/store/workers")]
	Task<ApiResponse<IReadOnlyList<WorkflowWorkerInfo>>> ListWorkersAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Lists the connectors of the hub. See <see cref="IWorkflowConnectorStore.ListConnectorsAsync"/>.</summary>
	[Get("/v1/api/{taskHub}/store/connectors")]
	Task<ApiResponse<IReadOnlyList<WorkflowConnectorVersion>>> ListConnectorsAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Reads one connector version. See <see cref="IWorkflowConnectorStore.GetConnectorAsync"/>.</summary>
	[Get("/v1/api/{taskHub}/store/connectors/{name}/versions/{version}")]
	Task<ApiResponse<WorkflowConnectorVersion>> GetConnectorAsync(string taskHub, string name, int version, [Query] string? knownSha256 = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Opens the hub's server-sent event stream of changes, of one instance when it is named — see <see cref="IWorkflowChangeFeed"/>.
	/// </summary>
	/// <remarks>
	/// Raw, because a stream is no body to deserialize: Refit hands the response over when its headers arrive, and
	/// <see cref="HttpWorkflowStore"/> reads it from there. Asks for <c>text/event-stream</c>, which a forwarder in front of the
	/// server needs to know that a quiet connection is meant to be one. Answers <c>501</c> for a hub whose store has no change
	/// feed, and <c>404</c> from a server that predates the route.
	/// </remarks>
	[Get("/v1/api/{taskHub}/store/changes")]
	[Headers("Accept: text/event-stream")]
	Task<HttpResponseMessage> OpenChangesAsync(string taskHub, [Query] string? instanceId = null, CancellationToken cancellationToken = default);

	/// <summary>Creates this task hub's backing resources if they do not already exist. Admin plane — see <see cref="HttpWorkflowStore"/>'s remarks on lifecycle auth.</summary>
	[Post("/v1/api/{taskHub}/admin/create")]
	Task<ApiResponse<string>> CreateHubAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Deletes this task hub's backing resources and everything in them. Admin plane — see <see cref="HttpWorkflowStore"/>'s remarks on lifecycle auth.</summary>
	[Delete("/v1/api/{taskHub}/admin")]
	Task<ApiResponse<string>> DeleteHubAsync(string taskHub, CancellationToken cancellationToken = default);
}
