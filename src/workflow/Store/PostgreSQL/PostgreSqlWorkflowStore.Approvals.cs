// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowApprovalStore"/> surface, over <c>WORKFLOW.APPROVALS</c> and
/// <c>WORKFLOW.APPROVAL_NOTICES</c>.
/// </summary>
/// <remarks>
/// Only reading, deciding and delivering live here. Opening, closing and timing out approvals is part of the checkpoint,
/// which <c>SP_CHECKPOINT_WORKFLOW</c> applies in its own transaction.
/// </remarks>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowApprovalStore
{
	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="approvalId"/> is <see langword="null"/>, empty, or white space.</exception>
	async Task<WorkflowApproval?> IWorkflowApprovalStore.GetApprovalAsync(string approvalId, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(approvalId);

		const string sql = "SELECT * FROM WORKFLOW.FN_GET_APPROVAL(@P_HUB, @P_APPROVAL_ID)";

		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_GET_APPROVAL, () => DataSource.ExecuteReaderFirstAsync(sql, record => Task.FromResult(ReadApproval(record)), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_APPROVAL_ID", approvalId);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The page size of <paramref name="query"/> is zero or negative.</exception>
	async Task<WorkflowApprovalQueryResult> IWorkflowApprovalStore.QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.PageSize, nameof(query));

		int pageSize = Math.Min(query.PageSize, Options.MaxPageSize);

		// The workflow query's cursor shape, holding the last row's request time and approval id.
		ContinuationTokenPayload? cursor = DecodeContinuationToken(query.ContinuationToken);

		const string sql = """
			SELECT * FROM WORKFLOW.FN_QUERY_APPROVALS(
				@P_HUB, @P_GROUP_NAMES, @P_INSTANCE_ID, @P_STATUSES, @P_PAGE_SIZE,
				@P_CONTINUATION_REQUESTED_AT, @P_CONTINUATION_APPROVAL_ID, @P_NAME_PATTERNS)
			""";

		long start = Stopwatch.GetTimestamp();
		try
		{
			List<WorkflowApproval> results = [];
			await foreach (WorkflowApproval approval in DataSource.ExecuteReaderStreamAsync(sql, record => Task.FromResult(ReadApproval(record)), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);

				// An empty list stays an empty array, which includes nothing; only an absent filter is NULL.
				parameters.Add(OptionalTextArrayParameter("P_GROUP_NAMES", query.GroupNames?.ToArray()));
				parameters.AddWithValue("P_INSTANCE_ID", (object?)query.InstanceId ?? DBNull.Value);
				parameters.Add(OptionalTextArrayParameter("P_STATUSES", query.Statuses?.Select(status => status.ToString()).ToArray()));
				parameters.AddWithValue("P_PAGE_SIZE", pageSize);
				parameters.AddWithValue("P_CONTINUATION_REQUESTED_AT", (object?)AsUtc(cursor?.ExecutionCreatedAt) ?? DBNull.Value);
				parameters.AddWithValue("P_CONTINUATION_APPROVAL_ID", (object?)cursor?.InstanceId ?? DBNull.Value);
				parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", query.AllowedNamePatterns));
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(approval);
			}

			string? nextToken = results.Count == pageSize
				? EncodeContinuationToken(results[^1].Request.RequestedAt, results[^1].Request.ApprovalId, descending: false)
				: null;

			return new WorkflowApprovalQueryResult { Approvals = results, ContinuationToken = nextToken };
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_QUERY_APPROVALS, start);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="resolution"/> is <see langword="null"/>.</exception>
	async Task<WorkflowApprovalResolveResult> IWorkflowApprovalStore.ResolveApprovalAsync(WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(resolution);

		const string sql = """
			CALL WORKFLOW.SP_RESOLVE_APPROVAL(@P_HUB, @P_APPROVAL_ID, @P_DECISION, @P_REASON,
				@P_DECIDED_BY, @P_TARGET_INSTANCE_ID, @P_PAYLOAD, @P_AVAILABLE_AT, NULL, @P_CHANGE_PAYLOADS)
			""";

		try
		{
			string[] workTargets = [resolution.Message.TargetInstanceId];
			ResolvedApproval? resolved = await ExecuteSignalingAsync(workTargets, () => Metrics.RecordCommandAsync(StoreMetrics.OPERATION_RESOLVE_APPROVAL, () => DataSource.ExecuteReaderFirstAsync(sql, record => Task.FromResult(new ResolvedApproval(record.GetFieldValue<string>(0), record.IsDBNull(1) ? [] : record.GetFieldValue<string[]>(1))), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_APPROVAL_ID", resolution.ApprovalId);
				parameters.AddWithValue("P_DECISION", resolution.Result.Decision.ToString());
				parameters.AddWithValue("P_REASON", (object?)resolution.Result.Reason ?? DBNull.Value);
				parameters.AddWithValue("P_DECIDED_BY", (object?)resolution.DecidedBy ?? DBNull.Value);
				parameters.AddWithValue("P_TARGET_INSTANCE_ID", resolution.Message.TargetInstanceId);
				parameters.AddWithValue("P_PAYLOAD", resolution.Message.Payload);
				parameters.AddWithValue("P_AVAILABLE_AT", (object?)AsUtc(resolution.Message.AvailableAt) ?? DBNull.Value);
				parameters.Add(TextArrayParameter("P_CHANGE_PAYLOADS", []));
			}, cancellationToken: cancellationToken))).ConfigureAwait(false);

			// A refused decision comes back with no payload, and signals nothing.
			if (resolved!.ChangePayloads.Length > 0)
			{
				EnqueueSignals(workTargets, resolved.ChangePayloads);
			}

			return Enum.Parse<WorkflowApprovalResolveResult>(resolved.Result);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <summary>What a decision returned.</summary>
	/// <param name="Result">The name of the <see cref="WorkflowApprovalResolveResult"/>.</param>
	/// <param name="ChangePayloads">The change payload of an accepted decision, none otherwise.</param>
	private sealed record ResolvedApproval(string Result, string[] ChangePayloads);

	/// <inheritdoc />
	/// <remarks>Polls: no notification covers approval notices. Cancellation ends the wait with an <see cref="OperationCanceledException"/>.</remarks>
	async Task<WorkflowApprovalNoticeClaim?> IWorkflowApprovalStore.TryClaimApprovalNoticeAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken)
	{
		DateTimeOffset deadline = TimeProvider.GetUtcNow() + receiveTimeout;

		while (true)
		{
			WorkflowApprovalNoticeClaim? claim = await TryClaimApprovalNoticeOnceAsync(cancellationToken).ConfigureAwait(false);
			if (claim is not null)
			{
				return claim;
			}

			TimeSpan remaining = deadline - TimeProvider.GetUtcNow();
			if (remaining <= TimeSpan.Zero)
			{
				return null;
			}

			await Task.Delay(remaining < _pollInterval ? remaining : _pollInterval, TimeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="noticeId"/> or <paramref name="lockToken"/> is <see langword="null"/>, empty, or white space, or <paramref name="noticeId"/> is not an id this store issued.</exception>
	/// <exception cref="LeaseLostException">The notice was claimed again since, or no longer exists, or <paramref name="lockToken"/> is not one this store issued.</exception>
	async Task IWorkflowApprovalStore.AcknowledgeApprovalNoticeAsync(string noticeId, string lockToken, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		Guid id = ParseId(noticeId, nameof(noticeId));
		Guid token = ParseLockToken(lockToken);

		const string sql = "CALL WORKFLOW.SP_ACKNOWLEDGE_APPROVAL_NOTICE(@P_HUB, @P_NOTICE_ID, @P_LOCK_TOKEN)";

		try
		{
			await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_ACKNOWLEDGE_APPROVAL_NOTICE, () => DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_NOTICE_ID", id);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="noticeId"/> or <paramref name="lockToken"/> is <see langword="null"/>, empty, or white space, or <paramref name="noticeId"/> is not an id this store issued.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="retryDelay"/> is negative.</exception>
	async Task IWorkflowApprovalStore.AbandonApprovalNoticeAsync(string noticeId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		ArgumentOutOfRangeException.ThrowIfLessThan(retryDelay, TimeSpan.Zero);
		Guid id = ParseId(noticeId, nameof(noticeId));
		if (!Guid.TryParse(lockToken, out Guid token))
		{
			// No lease of this store has such a token, so there is nothing to give up
			return;
		}

		const string sql = "CALL WORKFLOW.SP_ABANDON_APPROVAL_NOTICE(@P_HUB, @P_NOTICE_ID, @P_LOCK_TOKEN, @P_RETRY_DELAY)";

		try
		{
			await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_ABANDON_APPROVAL_NOTICE, () => DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_NOTICE_ID", id);
				parameters.AddWithValue("P_LOCK_TOKEN", token);
				parameters.AddWithValue("P_RETRY_DELAY", retryDelay);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	private async Task<WorkflowApprovalNoticeClaim?> TryClaimApprovalNoticeOnceAsync(CancellationToken cancellationToken)
	{
		const string sql = "SELECT * FROM WORKFLOW.FN_CLAIM_APPROVAL_NOTICE(@P_HUB, @P_LOCKED_BY, @P_LEASE_DURATION)";

		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_CLAIM_APPROVAL_NOTICE, () => DataSource.ExecuteReaderFirstAsync(sql, record => Task.FromResult(ReadApprovalNoticeClaim(record)), parameterConfigurator: parameters =>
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

	private static WorkflowApprovalNoticeClaim ReadApprovalNoticeClaim(IPostgreSqlRecord record) => new()
	{
		NoticeId = record.GetFieldValue<Guid>(record.GetOrdinal("notice_id")).ToString(),
		Kind = Enum.Parse<WorkflowApprovalNoticeKind>(record.GetFieldValue<string>(record.GetOrdinal("kind"))),
		Approval = ReadApproval(record),
		LockToken = record.GetFieldValue<Guid>(record.GetOrdinal("lock_token")).ToString(),
		LockedUntil = record.GetFieldValue<DateTime>(record.GetOrdinal("locked_until")),
		DequeueCount = record.GetFieldValue<int>(record.GetOrdinal("dequeue_count")),
	};

	private static WorkflowApproval ReadApproval(IPostgreSqlRecord record)
	{
		int reason = record.GetOrdinal("reason");
		int decidedBy = record.GetOrdinal("decided_by");
		int completedAt = record.GetOrdinal("completed_at");

		return new WorkflowApproval
		{
			Request = ReadApprovalRequest(record),
			Status = Enum.Parse<WorkflowApprovalStatus>(record.GetFieldValue<string>(record.GetOrdinal("status"))),
			Reason = record.IsDBNull(reason) ? null : record.GetFieldValue<string>(reason),
			DecidedBy = record.IsDBNull(decidedBy) ? null : record.GetFieldValue<string>(decidedBy),
			CompletedAt = record.IsDBNull(completedAt) ? null : record.GetFieldValue<DateTime>(completedAt),
		};
	}

	private static WorkflowApprovalRequest ReadApprovalRequest(IPostgreSqlRecord record) => new()
	{
		ApprovalId = record.GetFieldValue<string>(record.GetOrdinal("approval_id")),
		InstanceId = record.GetFieldValue<string>(record.GetOrdinal("instance_id")),
		ExecutionId = record.GetFieldValue<string>(record.GetOrdinal("execution_id")),
		TaskScheduledId = record.GetFieldValue<int>(record.GetOrdinal("task_scheduled_id")),
		GroupName = record.GetFieldValue<string>(record.GetOrdinal("group_name")),
		Description = record.GetFieldValue<string>(record.GetOrdinal("description")),
		RequestedAt = record.GetFieldValue<DateTime>(record.GetOrdinal("requested_at")),
		ExpiresAt = record.GetFieldValue<DateTime>(record.GetOrdinal("expires_at")),
	};

	/// <summary>Builds a <c>TEXT[]</c> filter parameter, sending an absent filter as SQL <c>NULL</c> and an empty one as an empty array.</summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send, or <see langword="null"/> for no filter.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter OptionalTextArrayParameter(string name, string[]? values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = (object?)values ?? DBNull.Value };
}
