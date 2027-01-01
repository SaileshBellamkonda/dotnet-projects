// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

internal sealed partial class PostgreSqlWorkflowStore
{
	/// <inheritdoc />
	async Task IWorkflowStore.CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(checkpoint);

		Guid token = ParseLockToken(checkpoint.LockToken);
		Guid[] consumedMessageIds = [.. checkpoint.ConsumedMessageIds.Select(id => ParseId(id, nameof(checkpoint)))];

		await ExecuteWritePathAsync(StoreMetrics.OPERATION_CHECKPOINT_WORKFLOW, () => CheckpointWorkflowCoreAsync(checkpoint, token, consumedMessageIds, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	async Task IWorkflowStore.CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(completion);
		Guid id = ParseId(completion.MessageId, nameof(completion));
		Guid token = ParseLockToken(completion.LockToken);

		const string sql = """
			CALL WORKFLOW.SP_COMPLETE_STEP(@P_HUB, @P_MESSAGE_ID, @P_LOCK_TOKEN,
				@P_RESPONSE_TARGET_INSTANCE_ID, @P_RESPONSE_PAYLOAD, @P_RESPONSE_AVAILABLE_AT, @P_CHANGE_PAYLOADS)
			""";

		try
		{
			string[] workTargets = [completion.Response.TargetInstanceId];
			string[]? payloads = await ExecuteSignalingAsync(workTargets, () => Metrics.RecordCommandAsync(StoreMetrics.OPERATION_COMPLETE_STEP, () => DataSource.ExecuteReaderFirstAsync(sql, ReadChangePayloadsAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_MESSAGE_ID", id);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
				parameters.AddWithValue("P_RESPONSE_TARGET_INSTANCE_ID", completion.Response.TargetInstanceId);
				parameters.AddWithValue("P_RESPONSE_PAYLOAD", completion.Response.Payload);
				parameters.AddWithValue("P_RESPONSE_AVAILABLE_AT", (object?)AsUtc(completion.Response.AvailableAt) ?? DBNull.Value);
				parameters.Add(TextArrayParameter("P_CHANGE_PAYLOADS", []));
			}, cancellationToken: cancellationToken))).ConfigureAwait(false);

			EnqueueSignals(workTargets, payloads ?? []);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	async Task IWorkflowStore.CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		await ExecuteWritePathAsync(StoreMetrics.OPERATION_CREATE_WORKFLOW, () => CreateWorkflowCoreAsync(request, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Issues <c>SP_CHECKPOINT_WORKFLOW</c> for one attempt.</summary>
	/// <remarks>
	/// <see cref="WorkflowStoreCheckpoint.State"/> may be <see langword="null"/>: a batch the engine discarded
	/// still consumes its messages but has no execution to describe. The routine's state parameters are all
	/// nullable, so a null snapshot passes <c>NULL</c> for every one of them rather than writing defaults over an
	/// instance that may have been purged.
	/// </remarks>
	private async Task CheckpointWorkflowCoreAsync(WorkflowStoreCheckpoint checkpoint, Guid lockToken, Guid[] consumedMessageIds, CancellationToken cancellationToken)
	{
		const string sql = """
			CALL WORKFLOW.SP_CHECKPOINT_WORKFLOW(
				@P_HUB, @P_INSTANCE_ID, @P_EXECUTION_ID, @P_EXECUTION_CREATED_AT, @P_LOCK_TOKEN,
				@P_HISTORY_SEQUENCE_NUMBERS, @P_HISTORY_PAYLOADS, @P_CONSUMED_MESSAGE_IDS,
				@P_WORKFLOW_TARGET_INSTANCE_IDS, @P_WORKFLOW_PAYLOADS, @P_WORKFLOW_AVAILABLE_ATS,
				@P_WORKFLOW_BOOTSTRAP_EXECUTION_IDS, @P_WORKFLOW_BOOTSTRAP_EXECUTION_CREATED_ATS,
				@P_WORKFLOW_BOOTSTRAP_NAMES, @P_WORKFLOW_BOOTSTRAP_VERSIONS, @P_WORKFLOW_REVIVES_TERMINAL_INSTANCE,
				@P_TIMER_TARGET_INSTANCE_IDS, @P_TIMER_PAYLOADS, @P_TIMER_AVAILABLE_ATS,
				@P_STEP_PAYLOADS, @P_STEP_AVAILABLE_ATS,
				@P_NAME, @P_VERSION, @P_RUN_STATUS,
				@P_INPUT, @P_OUTPUT, @P_CUSTOM_STATUS, @P_FAILURE_DETAILS, @P_TAGS::JSONB,
				@P_PARENT_INSTANCE_ID, @P_PARENT_EXECUTION_ID, @P_PARENT_TASK_SCHEDULED_ID,
				@P_SCHEDULED_START_TIME, @P_COMPLETED_TIME, @P_SIZE_BYTES, @P_COMPRESSED_SIZE_BYTES, @P_GENERATION,
				@P_PREVIOUS_EXECUTION_ID, @P_PREVIOUS_EXECUTION_CREATED_AT,
				@P_APPROVAL_IDS, @P_APPROVAL_EXECUTION_IDS, @P_APPROVAL_TASK_SCHEDULED_IDS, @P_APPROVAL_GROUP_NAMES,
				@P_APPROVAL_DESCRIPTIONS, @P_APPROVAL_REQUESTED_ATS, @P_APPROVAL_EXPIRES_ATS,
				@P_APPROVAL_TIMEOUT_PAYLOADS, @P_APPROVAL_TIMEOUT_AVAILABLE_ATS,
				@P_CLOSED_APPROVAL_IDS, @P_WORKFLOW_REVIVES_FOR_RERUN, @P_PENDING_EVENTS, @P_WORKFLOW_BOOTSTRAP_IS_HIDDEN,
				@P_WORKFLOW_BOOTSTRAP_PARENT_INSTANCE_IDS, @P_WORKFLOW_BOOTSTRAP_PARENT_EXECUTION_IDS, @P_WORKFLOW_BOOTSTRAP_PARENT_TASK_IDS,
				@P_CHANGE_PAYLOADS, @P_WORKFLOW_BOOTSTRAP_FAIRNESS_KEYS,
				@P_STEP_LIMIT_NAMES, @P_STEP_LIMIT_KEYS, @P_STEP_PRIORITIES, @P_STEP_FAIRNESS_KEYS)
			""";

		WorkflowSnapshot? state = checkpoint.State;
		PriorWorkflowExecution? continuedFrom = checkpoint.ContinuedFrom;

		// Each checkpointed list backs several parallel-array parameters (the workflow-message list alone backs
		// thirteen), so a .Select(...).ToArray() per field re-enumerates the same list once per field. One indexed
		// loop per list fills every one of that list's pre-sized arrays in a single pass instead.
		IReadOnlyList<WorkflowHistoryEnvelope> historyEvents = checkpoint.NewHistoryEvents;
		long[] historySequenceNumbers = new long[historyEvents.Count];
		string[] historyPayloads = new string[historyEvents.Count];
		for (int i = 0; i < historyEvents.Count; i++)
		{
			historySequenceNumbers[i] = historyEvents[i].SequenceNumber;
			historyPayloads[i] = historyEvents[i].Payload;
		}

		IReadOnlyList<WorkflowOutboundMessage> workflowMessages = checkpoint.WorkflowMessages;
		string[] workflowTargetInstanceIds = new string[workflowMessages.Count];
		string[] workflowPayloads = new string[workflowMessages.Count];
		DateTime?[] workflowAvailableAts = new DateTime?[workflowMessages.Count];
		string?[] workflowBootstrapExecutionIds = new string?[workflowMessages.Count];
		DateTime?[] workflowBootstrapExecutionCreatedAts = new DateTime?[workflowMessages.Count];
		string?[] workflowBootstrapNames = new string?[workflowMessages.Count];
		string?[] workflowBootstrapVersions = new string?[workflowMessages.Count];
		bool[] workflowRevivesTerminalInstance = new bool[workflowMessages.Count];
		bool[] workflowRevivesForRerun = new bool[workflowMessages.Count];
		bool[] workflowBootstrapIsHidden = new bool[workflowMessages.Count];
		string?[] workflowBootstrapParentInstanceIds = new string?[workflowMessages.Count];
		string?[] workflowBootstrapParentExecutionIds = new string?[workflowMessages.Count];
		int?[] workflowBootstrapParentTaskIds = new int?[workflowMessages.Count];
		string?[] workflowBootstrapFairnessKeys = new string?[workflowMessages.Count];
		for (int i = 0; i < workflowMessages.Count; i++)
		{
			WorkflowOutboundMessage message = workflowMessages[i];
			workflowTargetInstanceIds[i] = message.TargetInstanceId;
			workflowPayloads[i] = message.Payload;
			workflowAvailableAts[i] = message.AvailableAt;
			workflowBootstrapExecutionIds[i] = message.TargetInstanceBootstrap?.ExecutionId;
			workflowBootstrapExecutionCreatedAts[i] = message.TargetInstanceBootstrap?.ExecutionCreatedAt;
			workflowBootstrapNames[i] = message.TargetInstanceBootstrap?.Name;
			workflowBootstrapVersions[i] = message.TargetInstanceBootstrap?.Version;
			workflowRevivesTerminalInstance[i] = message.RevivesTerminalInstance;
			workflowRevivesForRerun[i] = message.RevivesForRerun;
			workflowBootstrapIsHidden[i] = message.TargetInstanceBootstrap?.IsHidden ?? false;
			workflowBootstrapParentInstanceIds[i] = message.TargetInstanceBootstrap?.Parent?.Instance.InstanceId;
			workflowBootstrapParentExecutionIds[i] = message.TargetInstanceBootstrap?.Parent?.Instance.ExecutionId;
			workflowBootstrapParentTaskIds[i] = message.TargetInstanceBootstrap?.Parent?.TaskScheduleId;
			workflowBootstrapFairnessKeys[i] = message.TargetInstanceBootstrap?.FairnessKey;
		}

		IReadOnlyList<WorkflowOutboundMessage> timerMessages = checkpoint.TimerMessages;
		string[] timerTargetInstanceIds = new string[timerMessages.Count];
		string[] timerPayloads = new string[timerMessages.Count];
		DateTime?[] timerAvailableAts = new DateTime?[timerMessages.Count];
		for (int i = 0; i < timerMessages.Count; i++)
		{
			WorkflowOutboundMessage message = timerMessages[i];
			timerTargetInstanceIds[i] = message.TargetInstanceId;
			timerPayloads[i] = message.Payload;
			timerAvailableAts[i] = message.AvailableAt;
		}

		IReadOnlyList<WorkflowOutboundMessage> stepMessages = checkpoint.StepMessages;
		string[] stepPayloads = new string[stepMessages.Count];
		DateTime?[] stepAvailableAts = new DateTime?[stepMessages.Count];
		string?[] stepLimitNames = new string?[stepMessages.Count];
		string?[] stepLimitKeys = new string?[stepMessages.Count];
		short[] stepPriorities = new short[stepMessages.Count];
		string?[] stepFairnessKeys = new string?[stepMessages.Count];
		for (int i = 0; i < stepMessages.Count; i++)
		{
			WorkflowOutboundMessage message = stepMessages[i];
			stepPayloads[i] = message.Payload;
			stepAvailableAts[i] = message.AvailableAt;
			stepLimitNames[i] = message.Limit?.Name;
			stepLimitKeys[i] = message.Limit?.Key;
			stepPriorities[i] = (short)message.Priority;
			stepFairnessKeys[i] = message.FairnessKey;
		}

		IReadOnlyList<WorkflowStoreApprovalOpening> openings = checkpoint.Approvals?.Opened ?? [];
		string[] approvalIds = new string[openings.Count];
		string[] approvalExecutionIds = new string[openings.Count];
		int[] approvalTaskScheduledIds = new int[openings.Count];
		string[] approvalGroupNames = new string[openings.Count];
		string[] approvalDescriptions = new string[openings.Count];
		DateTime?[] approvalRequestedAts = new DateTime?[openings.Count];
		DateTime?[] approvalExpiresAts = new DateTime?[openings.Count];
		string[] approvalTimeoutPayloads = new string[openings.Count];
		DateTime?[] approvalTimeoutAvailableAts = new DateTime?[openings.Count];
		for (int i = 0; i < openings.Count; i++)
		{
			WorkflowStoreApprovalOpening opening = openings[i];
			WorkflowApprovalRequest approval = opening.Approval;
			approvalIds[i] = approval.ApprovalId;
			approvalExecutionIds[i] = approval.ExecutionId;
			approvalTaskScheduledIds[i] = approval.TaskScheduledId;
			approvalGroupNames[i] = approval.GroupName;
			approvalDescriptions[i] = approval.Description;
			approvalRequestedAts[i] = AsUtc(approval.RequestedAt);
			approvalExpiresAts[i] = AsUtc(approval.ExpiresAt);
			approvalTimeoutPayloads[i] = opening.TimeoutMessage.Payload;
			approvalTimeoutAvailableAts[i] = AsUtc(opening.TimeoutMessage.AvailableAt);
		}

		string[] workTargets = [checkpoint.InstanceId];
		string[]? payloads = await ExecuteSignalingAsync(workTargets, () => DataSource.ExecuteReaderFirstAsync(sql, ReadChangePayloadsAsync, parameterConfigurator: parameters =>
		{
			parameters.AddWithValue("P_HUB", HubName);
			parameters.AddWithValue("P_INSTANCE_ID", checkpoint.InstanceId);
			parameters.AddWithValue("P_EXECUTION_ID", checkpoint.ExecutionId);
			parameters.AddWithValue("P_EXECUTION_CREATED_AT", AsUtc(checkpoint.ExecutionCreatedAt));
			parameters.AddWithValue("P_LOCK_TOKEN", lockToken);

			parameters.Add(BigIntArrayParameter("P_HISTORY_SEQUENCE_NUMBERS", historySequenceNumbers));
			parameters.Add(TextArrayParameter("P_HISTORY_PAYLOADS", historyPayloads));
			parameters.Add(UuidArrayParameter("P_CONSUMED_MESSAGE_IDS", consumedMessageIds));

			parameters.Add(TextArrayParameter("P_WORKFLOW_TARGET_INSTANCE_IDS", workflowTargetInstanceIds));
			parameters.Add(TextArrayParameter("P_WORKFLOW_PAYLOADS", workflowPayloads));
			parameters.Add(TimestampArrayParameter("P_WORKFLOW_AVAILABLE_ATS", workflowAvailableAts));
			parameters.Add(NullableTextArrayParameter("P_WORKFLOW_BOOTSTRAP_EXECUTION_IDS", workflowBootstrapExecutionIds));
			parameters.Add(TimestampArrayParameter("P_WORKFLOW_BOOTSTRAP_EXECUTION_CREATED_ATS", workflowBootstrapExecutionCreatedAts));
			parameters.Add(NullableTextArrayParameter("P_WORKFLOW_BOOTSTRAP_NAMES", workflowBootstrapNames));
			parameters.Add(NullableTextArrayParameter("P_WORKFLOW_BOOTSTRAP_VERSIONS", workflowBootstrapVersions));
			parameters.Add(BooleanArrayParameter("P_WORKFLOW_REVIVES_TERMINAL_INSTANCE", workflowRevivesTerminalInstance));

			parameters.Add(TextArrayParameter("P_TIMER_TARGET_INSTANCE_IDS", timerTargetInstanceIds));
			parameters.Add(TextArrayParameter("P_TIMER_PAYLOADS", timerPayloads));
			parameters.Add(TimestampArrayParameter("P_TIMER_AVAILABLE_ATS", timerAvailableAts));

			parameters.Add(TextArrayParameter("P_STEP_PAYLOADS", stepPayloads));
			parameters.Add(TimestampArrayParameter("P_STEP_AVAILABLE_ATS", stepAvailableAts));

			parameters.AddWithValue("P_NAME", (object?)state?.Name ?? DBNull.Value);
			// A workflow started without a version records none, and the column takes no null, not even for a row that exists:
			// stored as empty, as at creation.
			parameters.AddWithValue("P_VERSION", state is null ? DBNull.Value : state.Version ?? string.Empty);
			parameters.AddWithValue("P_RUN_STATUS", NpgsqlDbType.Text, (object?)state?.Status.ToString() ?? DBNull.Value);
			parameters.AddWithValue("P_INPUT", (object?)state?.Input ?? DBNull.Value);
			parameters.AddWithValue("P_OUTPUT", (object?)state?.Output ?? DBNull.Value);
			parameters.AddWithValue("P_CUSTOM_STATUS", (object?)state?.CustomStatus ?? DBNull.Value);
			parameters.AddWithValue("P_FAILURE_DETAILS", (object?)SerializeFailureDetails(state?.FailureDetails) ?? DBNull.Value);
			parameters.AddWithValue("P_TAGS", NpgsqlDbType.Text, (object?)SerializeSnapshotTags(state?.Tags) ?? DBNull.Value);
			parameters.AddWithValue("P_PARENT_INSTANCE_ID", (object?)state?.Parent?.Instance.InstanceId ?? DBNull.Value);
			parameters.AddWithValue("P_PARENT_EXECUTION_ID", (object?)state?.Parent?.Instance.ExecutionId ?? DBNull.Value);
			parameters.AddWithValue("P_PARENT_TASK_SCHEDULED_ID", state?.Parent is null ? DBNull.Value : state.Parent.TaskScheduleId);
			parameters.AddWithValue("P_SCHEDULED_START_TIME", (object?)AsUtc(state?.ScheduledStartTime) ?? DBNull.Value);
			parameters.AddWithValue("P_COMPLETED_TIME", (object?)AsUtc(state?.CompletedTime) ?? DBNull.Value);
			parameters.AddWithValue("P_SIZE_BYTES", state?.Size ?? 0L);
			parameters.AddWithValue("P_COMPRESSED_SIZE_BYTES", state?.CompressedSize ?? 0L);
			parameters.AddWithValue("P_GENERATION", (object?)state?.Generation ?? DBNull.Value);

			parameters.AddWithValue("P_PREVIOUS_EXECUTION_ID", (object?)continuedFrom?.ExecutionId ?? DBNull.Value);
			parameters.AddWithValue("P_PREVIOUS_EXECUTION_CREATED_AT", continuedFrom is null ? DBNull.Value : AsUtc(continuedFrom.ExecutionCreatedAt));

			parameters.Add(TextArrayParameter("P_APPROVAL_IDS", approvalIds));
			parameters.Add(TextArrayParameter("P_APPROVAL_EXECUTION_IDS", approvalExecutionIds));
			parameters.Add(IntegerArrayParameter("P_APPROVAL_TASK_SCHEDULED_IDS", approvalTaskScheduledIds));
			parameters.Add(TextArrayParameter("P_APPROVAL_GROUP_NAMES", approvalGroupNames));
			parameters.Add(TextArrayParameter("P_APPROVAL_DESCRIPTIONS", approvalDescriptions));
			parameters.Add(TimestampArrayParameter("P_APPROVAL_REQUESTED_ATS", approvalRequestedAts));
			parameters.Add(TimestampArrayParameter("P_APPROVAL_EXPIRES_ATS", approvalExpiresAts));
			parameters.Add(TextArrayParameter("P_APPROVAL_TIMEOUT_PAYLOADS", approvalTimeoutPayloads));
			parameters.Add(TimestampArrayParameter("P_APPROVAL_TIMEOUT_AVAILABLE_ATS", approvalTimeoutAvailableAts));
			parameters.Add(TextArrayParameter("P_CLOSED_APPROVAL_IDS", checkpoint.Approvals?.Closed ?? []));
			parameters.Add(BooleanArrayParameter("P_WORKFLOW_REVIVES_FOR_RERUN", workflowRevivesForRerun));
			parameters.Add(OptionalTextArrayParameter("P_PENDING_EVENTS", state?.PendingEvents));
			parameters.Add(BooleanArrayParameter("P_WORKFLOW_BOOTSTRAP_IS_HIDDEN", workflowBootstrapIsHidden));
			parameters.Add(NullableTextArrayParameter("P_WORKFLOW_BOOTSTRAP_PARENT_INSTANCE_IDS", workflowBootstrapParentInstanceIds));
			parameters.Add(NullableTextArrayParameter("P_WORKFLOW_BOOTSTRAP_PARENT_EXECUTION_IDS", workflowBootstrapParentExecutionIds));
			parameters.Add(NullableIntegerArrayParameter("P_WORKFLOW_BOOTSTRAP_PARENT_TASK_IDS", workflowBootstrapParentTaskIds));
			parameters.Add(TextArrayParameter("P_CHANGE_PAYLOADS", []));
			parameters.Add(NullableTextArrayParameter("P_WORKFLOW_BOOTSTRAP_FAIRNESS_KEYS", workflowBootstrapFairnessKeys));
			parameters.Add(NullableTextArrayParameter("P_STEP_LIMIT_NAMES", stepLimitNames));
			parameters.Add(NullableTextArrayParameter("P_STEP_LIMIT_KEYS", stepLimitKeys));
			parameters.AddWithValue("P_STEP_PRIORITIES", NpgsqlDbType.Array | NpgsqlDbType.Smallint, stepPriorities);
			parameters.Add(NullableTextArrayParameter("P_STEP_FAIRNESS_KEYS", stepFairnessKeys));
		}, cancellationToken: cancellationToken)).ConfigureAwait(false);

		EnqueueSignals(workTargets, payloads ?? []);
	}

	/// <summary>Issues <c>SP_CREATE_WORKFLOW</c> for one attempt.</summary>
	private async Task CreateWorkflowCoreAsync(CreateWorkflowRequest request, CancellationToken cancellationToken)
	{
		const string sql = """
			CALL WORKFLOW.SP_CREATE_WORKFLOW(@P_HUB, @P_INSTANCE_ID, @P_EXECUTION_ID, @P_EXECUTION_CREATED_AT,
				@P_NAME, @P_VERSION, @P_START_MESSAGE_PAYLOAD, @P_TAGS::JSONB, @P_SCHEDULED_START_TIME,
				@P_DEDUPE_STATUSES, @P_IS_HIDDEN, @P_CHANGE_PAYLOADS, @P_FAIRNESS_KEY)
			""";

		string[] workTargets = [request.InstanceId];
		string[]? payloads = await ExecuteSignalingAsync(workTargets, () => DataSource.ExecuteReaderFirstAsync(sql, ReadChangePayloadsAsync, parameterConfigurator: parameters =>
		{
			parameters.AddWithValue("P_HUB", HubName);
			parameters.AddWithValue("P_INSTANCE_ID", request.InstanceId);
			parameters.AddWithValue("P_EXECUTION_ID", request.ExecutionId);
			parameters.AddWithValue("P_EXECUTION_CREATED_AT", AsUtc(request.ExecutionCreatedAt));
			parameters.AddWithValue("P_NAME", request.Name);
			parameters.AddWithValue("P_VERSION", request.Version);
			parameters.AddWithValue("P_START_MESSAGE_PAYLOAD", request.StartMessagePayload);
			parameters.AddWithValue("P_TAGS", NpgsqlDbType.Text, (object?)SerializeSnapshotTags(request.Tags) ?? DBNull.Value);
			parameters.AddWithValue("P_SCHEDULED_START_TIME", (object?)AsUtc(request.ScheduledStartTime) ?? DBNull.Value);

			// Always a real array: an empty permit list means "no existing instance may be replaced", which is also how
			// the routine reads NULL. Elsewhere in this store an empty status list is sent as NULL, meaning no filter.
			parameters.Add(WorkflowDedupeStatusArrayParameter("P_DEDUPE_STATUSES", request.DedupeStatuses));
			parameters.AddWithValue("P_IS_HIDDEN", request.IsHidden);
			parameters.Add(TextArrayParameter("P_CHANGE_PAYLOADS", []));
			parameters.AddWithValue("P_FAIRNESS_KEY", NpgsqlDbType.Text, (object?)request.FairnessKey ?? DBNull.Value);
		}, cancellationToken: cancellationToken)).ConfigureAwait(false);

		EnqueueSignals(workTargets, payloads ?? []);
	}
}
