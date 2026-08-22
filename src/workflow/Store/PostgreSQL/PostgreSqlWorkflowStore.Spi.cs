// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowStore"/> surface: the transport and atomic half of the engine's store SPI.
/// </summary>
/// <remarks>
/// The read half is on <see cref="PostgreSqlWorkflowStateStore"/>, which this class extends; see that file for why
/// the SPI is implemented explicitly.
/// <para>
/// The lifecycle members are <em>not</em> restated here. <c>CreateIfNotExistsAsync</c>, <c>DeleteAsync</c>,
/// <c>StartAsync</c> and <c>StopAsync</c> live on the main partial with signatures identical to
/// <see cref="IWorkflowStoreLifecycle"/>'s, so those methods satisfy the interface implicitly with nothing added
/// here. Only <see cref="PostgreSqlWorkflowStateStore.HubName"/> is declared in this file, because the store's own property spells the same
/// value <c>HubName</c>.
/// </para>
/// </remarks>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowStore, IWorkAvailableSignal
{
	/// <inheritdoc />
	/// <remarks>
	/// Deliberately <em>not</em> part of <see cref="IWorkflowStore"/>: most providers have no push signal, and
	/// correctness must never depend on one — the claim paths poll regardless, and treat a notification purely as
	/// a latency optimisation. Implemented here because this provider does have one, so a caller that knows to
	/// look for it can use it, and so the conformance suite has something to prove it against.
	/// </remarks>
	async Task IWorkAvailableSignal.WaitForWorkAsync(WorkflowWorkItemKind kind, TimeSpan timeout, CancellationToken cancellationToken)
		=> await WaitForWorkAsync(
			kind,
			timeout,
			cancellationToken).ConfigureAwait(false);

	/// <inheritdoc />
	async Task<WorkflowClaim?> IWorkflowMessageTransport.TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken)
	{
		DateTimeOffset deadline = TimeProvider.GetUtcNow() + receiveTimeout;

		while (true)
		{
			WorkflowClaim? claim = await TryClaimWorkflowOnceAsync(kind == WorkflowWorkItemKind.Entity, cancellationToken).ConfigureAwait(false);
			if (claim is not null)
			{
				return claim;
			}

			TimeSpan remaining = deadline - TimeProvider.GetUtcNow();
			if (remaining <= TimeSpan.Zero)
			{
				return null;
			}

			// Waits on the store's own notification when it has one, and degrades to a bounded sleep otherwise —
			// the signal is an optimisation, never the thing that determines whether work exists. Which is
			// exactly why the wait is capped at PollInterval rather than running to the caller's whole remaining
			// timeout: a notification raised between the claim attempt above and the registration below is
			// unobservable, so an uncapped wait turns one missed signal into a stall for the full fetch timeout.
			// The cap bounds that to one poll interval.
			TimeSpan wait = remaining < _pollInterval ? remaining : _pollInterval;
			await WaitForWorkAsync(kind, wait, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	async Task<DateTime> IWorkflowMessageTransport.RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		Guid token = ParseLockToken(lockToken);

		const string sql = "CALL WORKFLOW.SP_RENEW_WORKFLOW_LOCK(@P_HUB, @P_INSTANCE_ID, @P_LOCK_TOKEN, @P_LEASE_DURATION, NULL)";

		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_RENEW_WORKFLOW_LOCK, () => DataSource.ExecuteReaderFirstAsync(sql, record => Task.FromResult(record.GetFieldValue<DateTime>(0)), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", instanceId);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
				parameters.AddWithValue("P_LEASE_DURATION", Options.LeaseDuration);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	Task IWorkflowMessageTransport.AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken)
		=> ReleaseWorkflowClaimAsync(StoreMetrics.OPERATION_ABANDON_WORKFLOW, PostgreSqlIdentifiers.ABANDON_WORKFLOW, instanceId, lockToken, cancellationToken);

	/// <inheritdoc />
	Task IWorkflowMessageTransport.AbandonWorkflowAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken)
		=> AbandonWorkflowWithDelayAsync(instanceId, lockToken, retryDelay, cancellationToken);

	/// <inheritdoc />
	Task IWorkflowMessageTransport.ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken)
		=> ReleaseWorkflowClaimAsync(StoreMetrics.OPERATION_RELEASE_WORKFLOW, PostgreSqlIdentifiers.RELEASE_WORKFLOW, instanceId, lockToken, cancellationToken);

	/// <inheritdoc />
	async Task<StepClaim?> IWorkflowMessageTransport.TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken)
	{
		DateTimeOffset deadline = TimeProvider.GetUtcNow() + receiveTimeout;

		while (true)
		{
			StepClaim? claim = await TryClaimStepOnceAsync(cancellationToken).ConfigureAwait(false);
			if (claim is not null)
			{
				return claim;
			}

			TimeSpan remaining = deadline - TimeProvider.GetUtcNow();
			if (remaining <= TimeSpan.Zero)
			{
				return null;
			}

			// Capped at PollInterval for the reason given in TryClaimWorkflowAsync above.
			await WaitForWorkAsync(WorkflowWorkItemKind.Workflow, remaining < _pollInterval ? remaining : _pollInterval, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	async Task<DateTime> IWorkflowMessageTransport.RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		Guid id = ParseId(messageId, nameof(messageId));
		Guid token = ParseLockToken(lockToken);

		const string sql = "CALL WORKFLOW.SP_RENEW_STEP_LOCK(@P_HUB, @P_MESSAGE_ID, @P_LOCK_TOKEN, @P_LEASE_DURATION, NULL)";

		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_RENEW_STEP_LOCK, () => DataSource.ExecuteReaderFirstAsync(sql, record => Task.FromResult(record.GetFieldValue<DateTime>(0)), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_MESSAGE_ID", id);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
				parameters.AddWithValue("P_LEASE_DURATION", Options.LeaseDuration);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	async Task IWorkflowMessageTransport.AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		Guid id = ParseId(messageId, nameof(messageId));
		if (!Guid.TryParse(lockToken, out Guid token))
		{
			// No lease of this store has such a token, so there is nothing to give up
			return;
		}

		const string sql = "CALL WORKFLOW.SP_ABANDON_STEP(@P_HUB, @P_MESSAGE_ID, @P_LOCK_TOKEN)";

		try
		{
			await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_ABANDON_STEP, () => DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_MESSAGE_ID", id);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	async Task IWorkflowMessageTransport.AbandonStepAsync(string messageId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		Guid id = ParseId(messageId, nameof(messageId));
		if (!Guid.TryParse(lockToken, out Guid token))
		{
			// No lease of this store has such a token, so there is nothing to give up
			return;
		}

		const string sql = "CALL WORKFLOW.SP_ABANDON_STEP(@P_HUB, @P_MESSAGE_ID, @P_LOCK_TOKEN, @P_RETRY_DELAY)";

		try
		{
			await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_ABANDON_STEP, () => DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_MESSAGE_ID", id);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
				parameters.AddWithValue("P_RETRY_DELAY", retryDelay);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	async Task IWorkflowMessageTransport.SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(messages);

		if (messages.Count == 0)
		{
			return;
		}

		await ExecuteWritePathAsync(StoreMetrics.OPERATION_SEND_MESSAGES, () => SendMessagesCoreAsync(messages, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <remarks><c>WORKFLOW.SP_SEND_MESSAGES</c> and the routines that recompute an instance's visibility hold what this promises.</remarks>
	bool IWorkflowMessageTransport.CanReviveForRerun => true;

	/// <summary>Issues <c>SP_SEND_MESSAGES</c> for one attempt.</summary>
	/// <remarks>
	/// Routed through <see cref="ExecuteWritePathAsync"/>, not a bare try/catch, because a bootstrap target (a
	/// message addressed to an instance that does not exist yet) can insert a fresh <c>EXECUTIONS</c> row here —
	/// the same partitioned table <c>SP_CHECKPOINT_WORKFLOW</c> and <c>SP_CREATE_WORKFLOW</c> write to — so this
	/// call can hit the same "no partition found for row" condition they can.
	/// </remarks>
	private async Task SendMessagesCoreAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken)
	{
		const string sql = """
			CALL WORKFLOW.SP_SEND_MESSAGES(@P_HUB, @P_TARGET_INSTANCE_IDS, @P_PAYLOADS, @P_AVAILABLE_ATS, @P_REVIVES_TERMINAL_INSTANCE,
				@P_BOOTSTRAP_EXECUTION_IDS, @P_BOOTSTRAP_EXECUTION_CREATED_ATS, @P_BOOTSTRAP_NAMES, @P_BOOTSTRAP_VERSIONS,
				@P_REVIVES_FOR_RERUN, @P_BOOTSTRAP_IS_HIDDEN,
				@P_BOOTSTRAP_PARENT_INSTANCE_IDS, @P_BOOTSTRAP_PARENT_EXECUTION_IDS, @P_BOOTSTRAP_PARENT_TASK_IDS)
			""";

		await DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
		{
			parameters.AddWithValue("P_HUB", HubName);
			parameters.Add(TextArrayParameter("P_TARGET_INSTANCE_IDS", messages.Select(m => m.TargetInstanceId)));
			parameters.Add(TextArrayParameter("P_PAYLOADS", messages.Select(m => m.Payload)));
			parameters.Add(TimestampArrayParameter("P_AVAILABLE_ATS", messages.Select(m => m.AvailableAt)));
			parameters.Add(BooleanArrayParameter("P_REVIVES_TERMINAL_INSTANCE", messages.Select(m => m.RevivesTerminalInstance)));
			parameters.Add(NullableTextArrayParameter("P_BOOTSTRAP_EXECUTION_IDS", messages.Select(m => m.TargetInstanceBootstrap?.ExecutionId)));
			parameters.Add(TimestampArrayParameter("P_BOOTSTRAP_EXECUTION_CREATED_ATS", messages.Select(m => m.TargetInstanceBootstrap?.ExecutionCreatedAt)));
			parameters.Add(NullableTextArrayParameter("P_BOOTSTRAP_NAMES", messages.Select(m => m.TargetInstanceBootstrap?.Name)));
			parameters.Add(NullableTextArrayParameter("P_BOOTSTRAP_VERSIONS", messages.Select(m => m.TargetInstanceBootstrap?.Version)));
			parameters.Add(BooleanArrayParameter("P_REVIVES_FOR_RERUN", messages.Select(m => m.RevivesForRerun)));
			parameters.Add(BooleanArrayParameter("P_BOOTSTRAP_IS_HIDDEN", messages.Select(m => m.TargetInstanceBootstrap?.IsHidden ?? false)));
			parameters.Add(NullableTextArrayParameter("P_BOOTSTRAP_PARENT_INSTANCE_IDS", messages.Select(m => m.TargetInstanceBootstrap?.Parent?.Instance.InstanceId)));
			parameters.Add(NullableTextArrayParameter("P_BOOTSTRAP_PARENT_EXECUTION_IDS", messages.Select(m => m.TargetInstanceBootstrap?.Parent?.Instance.ExecutionId)));
			parameters.Add(NullableIntegerArrayParameter("P_BOOTSTRAP_PARENT_TASK_IDS", messages.Select(m => m.TargetInstanceBootstrap?.Parent?.TaskScheduleId)));
		}, cancellationToken: cancellationToken).ConfigureAwait(false);
	}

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
				@P_RESPONSE_TARGET_INSTANCE_ID, @P_RESPONSE_PAYLOAD, @P_RESPONSE_AVAILABLE_AT)
			""";

		try
		{
			await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_COMPLETE_STEP, () => DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_MESSAGE_ID", id);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
				parameters.AddWithValue("P_RESPONSE_TARGET_INSTANCE_ID", completion.Response.TargetInstanceId);
				parameters.AddWithValue("P_RESPONSE_PAYLOAD", completion.Response.Payload);
				parameters.AddWithValue("P_RESPONSE_AVAILABLE_AT", (object?)AsUtc(completion.Response.AvailableAt) ?? DBNull.Value);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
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
	/// <see cref="WorkflowStoreCheckpoint.State"/> may be <see langword="null"/> — a batch the engine discarded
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
				@P_WORKFLOW_BOOTSTRAP_PARENT_INSTANCE_IDS, @P_WORKFLOW_BOOTSTRAP_PARENT_EXECUTION_IDS, @P_WORKFLOW_BOOTSTRAP_PARENT_TASK_IDS)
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
		for (int i = 0; i < stepMessages.Count; i++)
		{
			stepPayloads[i] = stepMessages[i].Payload;
			stepAvailableAts[i] = stepMessages[i].AvailableAt;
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

		await DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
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
		}, cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Issues <c>SP_CREATE_WORKFLOW</c> for one attempt.</summary>
	private async Task CreateWorkflowCoreAsync(CreateWorkflowRequest request, CancellationToken cancellationToken)
	{
		const string sql = """
			CALL WORKFLOW.SP_CREATE_WORKFLOW(@P_HUB, @P_INSTANCE_ID, @P_EXECUTION_ID, @P_EXECUTION_CREATED_AT,
				@P_NAME, @P_VERSION, @P_START_MESSAGE_PAYLOAD, @P_TAGS::JSONB, @P_SCHEDULED_START_TIME,
				@P_DEDUPE_STATUSES, @P_IS_HIDDEN)
			""";

		await DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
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
		}, cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Parses the lock token of an operation that needs the lease it names.</summary>
	/// <param name="lockToken">The token the caller holds.</param>
	/// <returns>The token.</returns>
	/// <exception cref="LeaseLostException">The token is not one this store issues, so it names no lease.</exception>
	/// <remarks>Abandon and release do not use this: giving up a lease that does not exist is already the intended outcome.</remarks>
	private static Guid ParseLockToken(string lockToken)
		=> Guid.TryParse(lockToken, out Guid token)
			? token
			: throw new LeaseLostException("The lock token is not one this store issued, so no lease is held under it.");

	/// <summary>Parses the id of a step message or of an approval notice.</summary>
	/// <param name="id">The id the caller names.</param>
	/// <param name="parameterName">The parameter that carries the id.</param>
	/// <returns>The id.</returns>
	/// <exception cref="ArgumentException">The id is not one this store issues. The message does not repeat it.</exception>
	private static Guid ParseId(string id, string parameterName)
		=> Guid.TryParse(id, out Guid parsed)
			? parsed
			: throw new ArgumentException("The id of the message or notice is not one this store issued.", parameterName);

	private async Task<WorkflowClaim?> TryClaimWorkflowOnceAsync(bool isEntity, CancellationToken cancellationToken)
	{
		const string sql = "SELECT * FROM WORKFLOW.FN_CLAIM_WORKFLOW(@P_HUB, @P_IS_ENTITY, @P_LOCKED_BY, @P_LEASE_DURATION, @P_MAX_MESSAGES)";

		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_CLAIM_WORKFLOW, () => DataSource.ExecuteReaderFirstAsync(sql, ReadWorkflowClaimAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_IS_ENTITY", isEntity);
				parameters.AddWithValue("P_LOCKED_BY", Options.WorkerId);
				parameters.AddWithValue("P_LEASE_DURATION", Options.LeaseDuration);

				// Bounds what one claim ingests, so a hot instance cannot hand a worker an unbounded message
				// array. The routine treats NULL as unbounded, which is what a non-positive setting means here.
				parameters.AddWithValue(
					"P_MAX_MESSAGES",
					Options.MaxMessagesPerClaim > 0 ? Options.MaxMessagesPerClaim : DBNull.Value);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	private async Task<StepClaim?> TryClaimStepOnceAsync(CancellationToken cancellationToken)
	{
		const string sql = "SELECT * FROM WORKFLOW.FN_CLAIM_STEP(@P_HUB, @P_LOCKED_BY, @P_LEASE_DURATION)";

		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_CLAIM_STEP, () => DataSource.ExecuteReaderFirstAsync(sql, ReadStepClaimAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_LOCKED_BY", Options.WorkerId);
				parameters.AddWithValue("P_LEASE_DURATION", Options.LeaseDuration);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <summary>Runs one of the two byte-identical give-up-the-claim routines.</summary>
	/// <remarks>
	/// Abandon and release are separate routines that do the same thing, so they share one caller here. Neither
	/// raises on a lease mismatch — the <c>WHERE</c> simply matches no rows — which is the contract both the SPI
	/// and the conformance suite state.
	/// </remarks>
	private async Task ReleaseWorkflowClaimAsync(string operation, string routine, string instanceId, string lockToken, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		if (!Guid.TryParse(lockToken, out Guid token))
		{
			// No lease of this store has such a token, so there is nothing to give up
			return;
		}

		string sql = $"CALL {PostgreSqlIdentifiers.Routine(routine)}(@P_HUB, @P_INSTANCE_ID, @P_LOCK_TOKEN)";

		try
		{
			await Metrics.RecordCommandAsync(operation, () => DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", instanceId);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <summary>Abandons a workflow claim with a backoff hold, via the delay-aware branch of <c>SP_ABANDON_WORKFLOW</c>.</summary>
	/// <remarks>
	/// Kept separate from <see cref="ReleaseWorkflowClaimAsync"/> rather than adding an optional parameter there:
	/// that helper is shared with <c>SP_RELEASE_WORKFLOW</c>, whose signature never gained a delay parameter, so a
	/// single shared call text cannot serve both without conditionally omitting <c>@P_RETRY_DELAY</c> per routine —
	/// simpler as its own method than a shared one carrying a parameter one of its two callers can never use.
	/// </remarks>
	private async Task AbandonWorkflowWithDelayAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		if (!Guid.TryParse(lockToken, out Guid token))
		{
			// No lease of this store has such a token, so there is nothing to give up
			return;
		}

		const string sql = "CALL WORKFLOW.SP_ABANDON_WORKFLOW(@P_HUB, @P_INSTANCE_ID, @P_LOCK_TOKEN, @P_RETRY_DELAY)";

		try
		{
			await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_ABANDON_WORKFLOW, () => DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", instanceId);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
				parameters.AddWithValue("P_RETRY_DELAY", retryDelay);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	private static Task<WorkflowClaim> ReadWorkflowClaimAsync(IPostgreSqlRecord record)
	{
		Guid[] messageIds = record.GetFieldValue<Guid[]>(record.GetOrdinal("message_ids"));
		string[] messagePayloads = record.GetFieldValue<string[]>(record.GetOrdinal("message_payloads"));

		List<WorkflowMessageEnvelope> messages = new(messageIds.Length);
		for (int i = 0; i < messageIds.Length; i++)
		{
			messages.Add(new WorkflowMessageEnvelope { MessageId = messageIds[i].ToString(), Payload = messagePayloads[i] });
		}

		return Task.FromResult(new WorkflowClaim
		{
			InstanceId = record.GetFieldValue<string>(record.GetOrdinal("instance_id")),
			ExecutionId = record.GetFieldValue<string>(record.GetOrdinal("execution_id")),
			ExecutionCreatedAt = record.GetFieldValue<DateTime>(record.GetOrdinal("execution_created_at")),
			LockToken = record.GetFieldValue<Guid>(record.GetOrdinal("lock_token")).ToString(),
			LockedUntil = record.GetFieldValue<DateTime>(record.GetOrdinal("locked_until")),
			DequeueCount = record.GetFieldValue<int>(record.GetOrdinal("dequeue_count")),
			Messages = messages,
		});
	}

	private static Task<StepClaim> ReadStepClaimAsync(IPostgreSqlRecord record) =>
		Task.FromResult(new StepClaim
		{
			MessageId = record.GetFieldValue<Guid>(record.GetOrdinal("message_id")).ToString(),
			InstanceId = record.GetFieldValue<string>(record.GetOrdinal("instance_id")),
			ExecutionId = record.GetFieldValue<string>(record.GetOrdinal("execution_id")),
			LockToken = record.GetFieldValue<Guid>(record.GetOrdinal("lock_token")).ToString(),
			LockedUntil = record.GetFieldValue<DateTime>(record.GetOrdinal("locked_until")),
			DequeueCount = record.GetFieldValue<int>(record.GetOrdinal("dequeue_count")),
			Payload = record.GetFieldValue<string>(record.GetOrdinal("payload")),
		});

	private static NpgsqlParameter WorkflowDedupeStatusArrayParameter(string name, IReadOnlyList<WorkflowStatus> statuses) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Text)
		{
			Value = statuses.Select(status => status.ToString()).ToArray(),
		};

	private static string? SerializeFailureDetails(FailureDetails? failureDetails)
		=> failureDetails is null ? null : _failurePayloadSerializer.Serialize(failureDetails);

	private static string? SerializeSnapshotTags(IReadOnlyDictionary<string, string>? tags)
		=> tags is { Count: > 0 } ? SerializeTags(new Dictionary<string, string>(tags)) : null;

}
