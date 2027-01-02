// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Every metric this provider emits, published on <see cref="WorkflowInfrastructureMeter"/> — the same meter
/// <c>Workflow.Store.PostgreSQL</c>'s own <c>StoreMetrics</c> (an independent type in a separate assembly; the two
/// providers share no code) publishes on, and the one <c>WorkflowObservabilityExtensions.AddWorkflowObservability</c>
/// already collects.
/// </summary>
/// <remarks>
/// Before this type, <c>Workflow.Store.Http</c> emitted nothing. Uses the same <c>OPERATION_TAG</c> operation-name
/// values as the PostgreSQL provider's own instrument, so a dashboard can compare the two providers' latency for
/// the "same" logical call — deliberate, since both implement the identical <c>IWorkflowStore</c>/
/// <c>IWorkflowStateStore</c> SPI.
/// </remarks>
/// <param name="meterFactory">
/// Resolved from DI when a host registers one; <see langword="null"/> falls back to
/// <see cref="WorkflowInfrastructureMeter.Instance"/> directly, matching <c>DatabaseSteps</c>'s own convention.
/// </param>
internal sealed class StoreMetrics(IMeterFactory? meterFactory)
{
	/// <summary>Tags a measurement with the store operation it describes.</summary>
	internal const string OPERATION_TAG = "workflow.store.operation";

	/// <summary>Tags a measurement with how the call ended.</summary>
	internal const string OUTCOME_TAG = "workflow.store.outcome";

	/// <summary>The call transported successfully — regardless of the response's HTTP status; the caller interprets that.</summary>
	internal const string OUTCOME_SUCCESS = "success";

	/// <summary>The call never reached a response: a transport-level failure translated into <c>TransientWorkflowStoreException</c>.</summary>
	internal const string OUTCOME_TRANSPORT_ERROR = "transport_error";

	// ---- Operation names — matching Workflow.Store.PostgreSQL's own StoreMetrics values for the shared operations. ----

	internal const string OPERATION_CREATE_HUB = "create_hub";
	internal const string OPERATION_DELETE_HUB = "delete_hub";
	internal const string OPERATION_CLAIM_WORKFLOW = "claim_workflow";
	internal const string OPERATION_CLAIM_STEP = "claim_step";
	internal const string OPERATION_RENEW_WORKFLOW_LOCK = "renew_workflow_lock";
	internal const string OPERATION_RENEW_STEP_LOCK = "renew_step_lock";
	internal const string OPERATION_ABANDON_WORKFLOW = "abandon_workflow";
	internal const string OPERATION_RELEASE_WORKFLOW = "release_workflow";
	internal const string OPERATION_ABANDON_STEP = "abandon_step";
	internal const string OPERATION_COMPLETE_STEP = "complete_step";
	internal const string OPERATION_SEND_MESSAGES = "send_messages";
	internal const string OPERATION_CHECKPOINT_WORKFLOW = "checkpoint_workflow";
	internal const string OPERATION_CREATE_WORKFLOW = "create_workflow";
	internal const string OPERATION_GET_WORKFLOW_STATE = "get_workflow_state";
	internal const string OPERATION_GET_ALL_EXECUTION_STATES = "get_all_execution_states";
	internal const string OPERATION_GET_HISTORY_EVENTS = "get_history_events";
	internal const string OPERATION_GET_STEP_QUEUE = "get_step_queue";
	internal const string OPERATION_APPEND_LOGS = "append_logs";
	internal const string OPERATION_GET_LOGS = "get_logs";
	internal const string OPERATION_QUERY = "query";
	internal const string OPERATION_COUNT = "count";
	internal const string OPERATION_PURGE = "purge";
	internal const string OPERATION_GET_APPROVAL = "get_approval";
	internal const string OPERATION_QUERY_APPROVALS = "query_approvals";
	internal const string OPERATION_RESOLVE_APPROVAL = "resolve_approval";
	internal const string OPERATION_CLAIM_APPROVAL_NOTICE = "claim_approval_notice";
	internal const string OPERATION_ACKNOWLEDGE_APPROVAL_NOTICE = "acknowledge_approval_notice";
	internal const string OPERATION_ABANDON_APPROVAL_NOTICE = "abandon_approval_notice";
	internal const string OPERATION_REGISTER_WORKER = "register_worker";
	internal const string OPERATION_HEARTBEAT_WORKER = "heartbeat_worker";
	internal const string OPERATION_REMOVE_WORKER = "remove_worker";
	internal const string OPERATION_LIST_WORKERS = "list_workers";

	/// <summary>A read of one connector version.</summary>
	internal const string OPERATION_GET_CONNECTOR = "get_connector";

	/// <summary>A list of the connector versions.</summary>
	internal const string OPERATION_LIST_CONNECTORS = "list_connectors";

	private readonly Histogram<double> _requestDuration = (meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance)
		.CreateHistogram<double>("workflow.store.http.request.duration", "ms");

	/// <summary>Records one request's duration and outcome.</summary>
	/// <param name="operation">One of the <c>OPERATION_*</c> values.</param>
	/// <param name="outcome">One of <see cref="OUTCOME_SUCCESS"/> or <see cref="OUTCOME_TRANSPORT_ERROR"/>.</param>
	/// <param name="start">The <see cref="Stopwatch.GetTimestamp"/> value captured when the request began.</param>
	internal void RecordRequest(string operation, string outcome, long start)
		=> _requestDuration.Record(
			Stopwatch.GetElapsedTime(start).TotalMilliseconds,
			new KeyValuePair<string, object?>(OPERATION_TAG, operation),
			new KeyValuePair<string, object?>(OUTCOME_TAG, outcome));
}
