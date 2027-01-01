// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Every metric this provider emits, published on <see cref="WorkflowInfrastructureMeter"/> — the same meter the
/// step libraries (<c>DatabaseSteps</c>, <c>JsonHttpSteps</c>, ...) already publish adapter-level telemetry on, and
/// the one <c>WorkflowObservabilityExtensions.AddWorkflowObservability</c> already collects.
/// </summary>
/// <remarks>
/// Before this type, <c>Workflow.Store.PostgreSQL</c> emitted nothing: an operator could see a dispatcher turn took
/// 4s (<c>Workflow.Engine.EngineMetrics</c>) but not whether the store or the workflow body caused it. Mirrors
/// that type's shape one level down — one <see cref="Histogram{T}"/> tagged by <see cref="OPERATION_TAG"/> rather
/// than one histogram per SQL routine, for the same cardinality-discipline reason <c>EngineMetrics</c> tags
/// turns/steps by outcome instead of minting a series per code path.
/// </remarks>
/// <param name="meterFactory">
/// Resolved from DI when a host registers one; <see langword="null"/> falls back to
/// <see cref="WorkflowInfrastructureMeter.Instance"/> directly, matching <c>DatabaseSteps</c>'s own convention.
/// </param>
internal sealed class StoreMetrics(IMeterFactory? meterFactory)
{
	/// <summary>Tags a measurement with the store operation it describes.</summary>
	internal const string OPERATION_TAG = "workflow.store.operation";

	// ---- Operation names. ----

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
	internal const string OPERATION_CREATE_SCHEDULE = "create_schedule";
	internal const string OPERATION_GET_SCHEDULE = "get_schedule";
	internal const string OPERATION_QUERY_SCHEDULES = "query_schedules";
	internal const string OPERATION_UPDATE_SCHEDULE = "update_schedule";
	internal const string OPERATION_PAUSE_SCHEDULE = "pause_schedule";
	internal const string OPERATION_DELETE_SCHEDULE = "delete_schedule";
	internal const string OPERATION_CLAIM_SCHEDULE = "claim_schedule";
	internal const string OPERATION_COMPLETE_SCHEDULE_ROUND = "complete_schedule_round";
	internal const string OPERATION_START_SCHEDULED = "start_scheduled";
	internal const string OPERATION_GET_CONNECTOR = "get_connector";
	internal const string OPERATION_LIST_CONNECTORS = "list_connectors";
	internal const string OPERATION_PUBLISH_CONNECTOR = "publish_connector";
	internal const string OPERATION_SET_CONNECTOR_STATUS = "set_connector_status";
	internal const string OPERATION_SET_LIMIT = "set_limit";
	internal const string OPERATION_DELETE_LIMIT = "delete_limit";
	internal const string OPERATION_LIST_LIMITS = "list_limits";
	internal const string OPERATION_GET_LIMIT_USAGE = "get_limit_usage";
	internal const string OPERATION_GET_FAIRNESS_SETTINGS = "get_fairness_settings";
	internal const string OPERATION_SET_FAIRNESS_SETTINGS = "set_fairness_settings";
	internal const string OPERATION_GET_FAIRNESS_KEY = "get_fairness_key";
	internal const string OPERATION_SET_FAIRNESS_KEY = "set_fairness_key";
	internal const string OPERATION_DELETE_FAIRNESS_KEY = "delete_fairness_key";
	internal const string OPERATION_GET_FAIRNESS_USAGE = "get_fairness_usage";
	internal const string OPERATION_ADMIT_WAITING_STEPS = "admit_waiting_steps";

	private readonly Histogram<double> _commandDuration = (meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance)
		.CreateHistogram<double>("workflow.store.postgresql.command.duration", "ms");

	private readonly Counter<long> _listenReconnectCount = (meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance)
		.CreateCounter<long>("workflow.store.postgresql.listen.reconnect.count");

	private readonly Counter<long> _signalSendFailureCount = (meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance)
		.CreateCounter<long>("workflow.store.postgresql.signal.send.failure.count");

	/// <summary>Runs <paramref name="action"/>, recording its duration under <paramref name="operation"/> regardless of outcome.</summary>
	/// <typeparam name="T">The action's result type.</typeparam>
	/// <param name="operation">One of the <c>OPERATION_*</c> values.</param>
	/// <param name="action">The store call to time.</param>
	/// <returns>A task completing with <paramref name="action"/>'s result.</returns>
	internal async Task<T> RecordCommandAsync<T>(string operation, Func<Task<T>> action)
	{
		long start = Stopwatch.GetTimestamp();
		try
		{
			return await action().ConfigureAwait(false);
		}
		finally
		{
			RecordCommand(operation, start);
		}
	}

	/// <summary>Runs <paramref name="action"/>, recording its duration under <paramref name="operation"/> regardless of outcome.</summary>
	/// <param name="operation">One of the <c>OPERATION_*</c> values.</param>
	/// <param name="action">The store call to time.</param>
	/// <returns>A task completing once <paramref name="action"/> finishes.</returns>
	internal async Task RecordCommandAsync(string operation, Func<Task> action)
	{
		long start = Stopwatch.GetTimestamp();
		try
		{
			await action().ConfigureAwait(false);
		}
		finally
		{
			RecordCommand(operation, start);
		}
	}

	/// <summary>Records that the dedicated LISTEN connection reconnected after a connection loss.</summary>
	internal void RecordListenReconnect() => _listenReconnectCount.Add(1);

	/// <summary>Records that the store failed to send its notifications after a commit, or waited too long for the send when it ended.</summary>
	internal void RecordSignalSendFailure() => _signalSendFailureCount.Add(1);

	/// <summary>
	/// Records a command's duration directly, for a call site whose body does not fit <see cref="RecordCommandAsync{T}"/>'s
	/// single-expression shape (e.g. one that streams results via <c>await foreach</c>).
	/// </summary>
	/// <param name="operation">One of the <c>OPERATION_*</c> values.</param>
	/// <param name="start">The <see cref="Stopwatch.GetTimestamp"/> value captured when the command began.</param>
	internal void RecordCommand(string operation, long start)
		=> _commandDuration.Record(Stopwatch.GetElapsedTime(start).TotalMilliseconds, new KeyValuePair<string, object?>(OPERATION_TAG, operation));
}
