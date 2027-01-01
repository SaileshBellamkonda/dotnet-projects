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

		const string sql = "CALL WORKFLOW.SP_ABANDON_STEP(@P_HUB, @P_MESSAGE_ID, @P_LOCK_TOKEN, P_CHANGE_PAYLOADS => @P_CHANGE_PAYLOADS)";

		try
		{
			string[]? payloads = await ExecuteSignalingAsync([], () => Metrics.RecordCommandAsync(StoreMetrics.OPERATION_ABANDON_STEP, () => DataSource.ExecuteReaderFirstAsync(sql, ReadChangePayloadsAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_MESSAGE_ID", id);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
				parameters.Add(TextArrayParameter("P_CHANGE_PAYLOADS", []));
			}, cancellationToken: cancellationToken))).ConfigureAwait(false);

			EnqueueSignals([], payloads ?? []);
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

		const string sql = "CALL WORKFLOW.SP_ABANDON_STEP(@P_HUB, @P_MESSAGE_ID, @P_LOCK_TOKEN, @P_RETRY_DELAY, @P_CHANGE_PAYLOADS)";

		try
		{
			string[]? payloads = await ExecuteSignalingAsync([], () => Metrics.RecordCommandAsync(StoreMetrics.OPERATION_ABANDON_STEP, () => DataSource.ExecuteReaderFirstAsync(sql, ReadChangePayloadsAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_MESSAGE_ID", id);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
				parameters.AddWithValue("P_RETRY_DELAY", retryDelay);
				parameters.Add(TextArrayParameter("P_CHANGE_PAYLOADS", []));
			}, cancellationToken: cancellationToken))).ConfigureAwait(false);

			EnqueueSignals([], payloads ?? []);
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
				@P_BOOTSTRAP_PARENT_INSTANCE_IDS, @P_BOOTSTRAP_PARENT_EXECUTION_IDS, @P_BOOTSTRAP_PARENT_TASK_IDS,
				@P_CHANGE_PAYLOADS, @P_BOOTSTRAP_FAIRNESS_KEYS)
			""";

		string[] workTargets = [.. messages.Select(static message => message.TargetInstanceId).Distinct(StringComparer.Ordinal)];
		string[]? payloads = await ExecuteSignalingAsync(workTargets, () => DataSource.ExecuteReaderFirstAsync(sql, ReadChangePayloadsAsync, parameterConfigurator: parameters =>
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
			parameters.Add(TextArrayParameter("P_CHANGE_PAYLOADS", []));
			parameters.Add(NullableTextArrayParameter("P_BOOTSTRAP_FAIRNESS_KEYS", messages.Select(m => m.TargetInstanceBootstrap?.FairnessKey)));
		}, cancellationToken: cancellationToken)).ConfigureAwait(false);

		EnqueueSignals(workTargets, payloads ?? []);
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
		// The claim sends nothing (FALSE), and the payload of the change it names is built by the database beside the row, so
		// that the text is the one every other routine writes.
		const string sql = """
			SELECT c.*, WORKFLOW.FN_CHANGE_PAYLOAD(c.INSTANCE_ID, c.EXECUTION_ID, 'StepClaimed') AS CHANGE_PAYLOAD
			FROM WORKFLOW.FN_CLAIM_STEP(@P_HUB, @P_LOCKED_BY, @P_LEASE_DURATION, FALSE, @P_TURN) AS c
			""";

		// Taken before the call, so that calls running together take different turns, and given back when nothing was
		// claimed, so that an empty poll does not skip a level.
		int turn = Interlocked.Increment(ref _stepClaimTurn) - 1;
		bool isTurnUsed = false;

		try
		{
			ClaimedStep? claimed = await ExecuteSignalingAsync([], () => Metrics.RecordCommandAsync(StoreMetrics.OPERATION_CLAIM_STEP, () => DataSource.ExecuteReaderFirstAsync(sql, ReadClaimedStepAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_LOCKED_BY", Options.WorkerId);
				parameters.AddWithValue("P_LEASE_DURATION", Options.LeaseDuration);
				parameters.AddWithValue("P_TURN", turn);
			}, cancellationToken: cancellationToken))).ConfigureAwait(false);

			isTurnUsed = claimed is not null;
			if (claimed is null)
			{
				return null;
			}

			EnqueueSignals([], [claimed.ChangePayload]);
			return claimed.Claim;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			if (!isTurnUsed)
			{
				_ = Interlocked.Decrement(ref _stepClaimTurn);
			}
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

	private static async Task<ClaimedStep> ReadClaimedStepAsync(IPostgreSqlRecord record)
		=> new(await ReadStepClaimAsync(record).ConfigureAwait(false), record.GetFieldValue<string>(record.GetOrdinal("change_payload")));

	/// <summary>A step claim with the change payload that announces it.</summary>
	/// <param name="Claim">The claim.</param>
	/// <param name="ChangePayload">The payload of the <c>StepClaimed</c> change, to send once the claim is in the caller's hands.</param>
	private sealed record ClaimedStep(StepClaim Claim, string ChangePayload);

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
