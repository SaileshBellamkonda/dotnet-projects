// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowScheduleStore"/> surface, over <c>WORKFLOW.SCHEDULES</c>.
/// </summary>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowScheduleStore
{
	// The routines that write a schedule return no row, so each is read in the same command, which is one transaction.
	private const string SELECT_SCHEDULE_SQL = "SELECT * FROM WORKFLOW.FN_GET_SCHEDULE(@P_HUB, @P_SCHEDULE_ID)";

	private const string START_PARAMETERS_SQL = """
		@P_INSTANCE_IDS, @P_EXECUTION_IDS, @P_EXECUTION_CREATED_ATS, @P_NAMES, @P_VERSIONS, @P_START_PAYLOADS, @P_TAGS,
		@P_SCHEDULED_START_TIMES, @P_IS_HIDDEN
		""";

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
	async Task<WorkflowSchedule> IWorkflowScheduleStore.CreateScheduleAsync(WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(definition);

		const string sql = $"""
			CALL WORKFLOW.SP_CREATE_SCHEDULE(@P_HUB, @P_SCHEDULE_ID, @P_WORKFLOW_NAME, @P_WORKFLOW_VERSION, @P_INPUT, @P_TAGS,
				@P_IS_HIDDEN, @P_CRON, @P_INTERVAL, @P_TIME_ZONE_ID, @P_START_AT, @P_END_AT, @P_OVERLAP, @P_CATCH_UP_WINDOW,
				@P_NOTE, @P_NEXT_DUE_AT, @P_ACTOR, @P_FAIRNESS_KEY);
			{SELECT_SCHEDULE_SQL}
			""";

		WorkflowSchedule? created = await ReadOneScheduleAsync(StoreMetrics.OPERATION_CREATE_SCHEDULE, sql, parameters =>
		{
			AddDefinitionParameters(parameters, definition);
			parameters.AddWithValue("P_NEXT_DUE_AT", (object?)AsUtc(nextDueAt) ?? DBNull.Value);
			parameters.AddWithValue("P_ACTOR", (object?)actor ?? DBNull.Value);
		}, cancellationToken).ConfigureAwait(false);

		return created ?? throw new WorkflowStoreException($"The schedule '{definition.Id}' was not there after it was created.");
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space.</exception>
	async Task<WorkflowSchedule?> IWorkflowScheduleStore.GetScheduleAsync(string scheduleId, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		return await ReadOneScheduleAsync(StoreMetrics.OPERATION_GET_SCHEDULE, SELECT_SCHEDULE_SQL, parameters =>
		{
			parameters.AddWithValue("P_HUB", HubName);
			parameters.AddWithValue("P_SCHEDULE_ID", scheduleId);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The page size of <paramref name="query"/> is zero or negative.</exception>
	async Task<WorkflowScheduleQueryResult> IWorkflowScheduleStore.QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.PageSize, nameof(query));

		// The routine returns at most one row more than a hub's limit of schedules, the row that says there is a next page.
		int pageSize = Math.Min(Math.Min(query.PageSize, Options.MaxPageSize), WorkflowScheduleLimits.MAX_SCHEDULES_PER_HUB);
		ContinuationTokenPayload? cursor = DecodeContinuationToken(query.ContinuationToken);

		const string sql = """
			SELECT * FROM WORKFLOW.FN_QUERY_SCHEDULES(@P_HUB, @P_ID_PATTERN, @P_WORKFLOW_NAME_PATTERN, @P_NAME_PATTERNS,
				@P_PAGE_SIZE, @P_AFTER_ID)
			""";

		long start = Stopwatch.GetTimestamp();
		try
		{
			List<WorkflowSchedule> results = [];
			await foreach (WorkflowSchedule schedule in DataSource.ExecuteReaderStreamAsync(sql, record => Task.FromResult(ReadSchedule(record)), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_ID_PATTERN", (object?)query.IdPattern ?? DBNull.Value);
				parameters.AddWithValue("P_WORKFLOW_NAME_PATTERN", (object?)query.WorkflowNamePattern ?? DBNull.Value);
				parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", query.AllowedNamePatterns));
				parameters.AddWithValue("P_PAGE_SIZE", pageSize + 1);
				parameters.AddWithValue("P_AFTER_ID", (object?)cursor?.InstanceId ?? DBNull.Value);
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(schedule);
			}

			string? nextToken = null;
			if (results.Count > pageSize)
			{
				results.RemoveAt(pageSize);

				// The workflow query's cursor shape; only the id is read back.
				nextToken = EncodeContinuationToken(DateTime.UnixEpoch, results[^1].Definition.Id, descending: false);
			}

			return new WorkflowScheduleQueryResult { Schedules = results, ContinuationToken = nextToken };
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_QUERY_SCHEDULES, start);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
	async Task<WorkflowSchedule?> IWorkflowScheduleStore.UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(definition);

		const string sql = $"""
			CALL WORKFLOW.SP_UPDATE_SCHEDULE(@P_HUB, @P_SCHEDULE_ID, @P_WORKFLOW_NAME, @P_WORKFLOW_VERSION, @P_INPUT, @P_TAGS,
				@P_IS_HIDDEN, @P_CRON, @P_INTERVAL, @P_TIME_ZONE_ID, @P_START_AT, @P_END_AT, @P_OVERLAP, @P_CATCH_UP_WINDOW,
				@P_NOTE, @P_NEXT_DUE_AT, @P_EXPECTED_REVISION, @P_ACTOR, @P_FAIRNESS_KEY);
			{SELECT_SCHEDULE_SQL}
			""";

		return await ReadOneScheduleAsync(StoreMetrics.OPERATION_UPDATE_SCHEDULE, sql, parameters =>
		{
			AddDefinitionParameters(parameters, definition);
			parameters.AddWithValue("P_NEXT_DUE_AT", (object?)AsUtc(nextDueAt) ?? DBNull.Value);
			parameters.AddWithValue("P_EXPECTED_REVISION", expectedRevision);
			parameters.AddWithValue("P_ACTOR", (object?)actor ?? DBNull.Value);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space.</exception>
	async Task<WorkflowSchedule?> IWorkflowScheduleStore.SetSchedulePausedAsync(string scheduleId, bool paused, DateTime? nextDueAt, long? expectedRevision, string? actor, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		const string sql = $"""
			CALL WORKFLOW.SP_SET_SCHEDULE_PAUSED(@P_HUB, @P_SCHEDULE_ID, @P_PAUSED, @P_NEXT_DUE_AT, @P_EXPECTED_REVISION, @P_ACTOR);
			{SELECT_SCHEDULE_SQL}
			""";

		return await ReadOneScheduleAsync(StoreMetrics.OPERATION_PAUSE_SCHEDULE, sql, parameters =>
		{
			parameters.AddWithValue("P_HUB", HubName);
			parameters.AddWithValue("P_SCHEDULE_ID", scheduleId);
			parameters.AddWithValue("P_PAUSED", paused);
			parameters.AddWithValue("P_NEXT_DUE_AT", (object?)AsUtc(nextDueAt) ?? DBNull.Value);
			parameters.AddWithValue("P_EXPECTED_REVISION", (object?)expectedRevision ?? DBNull.Value);
			parameters.AddWithValue("P_ACTOR", (object?)actor ?? DBNull.Value);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space.</exception>
	async Task<bool> IWorkflowScheduleStore.DeleteScheduleAsync(string scheduleId, long? expectedRevision, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);

		const string sql = "CALL WORKFLOW.SP_DELETE_SCHEDULE(@P_HUB, @P_SCHEDULE_ID, NULL, @P_EXPECTED_REVISION)";

		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_DELETE_SCHEDULE, () => DataSource.ExecuteReaderFirstAsync(sql, record => Task.FromResult(record.GetFieldValue<bool>(0)), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_SCHEDULE_ID", scheduleId);
				parameters.AddWithValue("P_EXPECTED_REVISION", NpgsqlDbType.Bigint, (object?)expectedRevision ?? DBNull.Value);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="leaseDuration"/> is zero or negative.</exception>
	async Task<WorkflowScheduleClaim?> IWorkflowScheduleStore.TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leaseDuration, TimeSpan.Zero);

		const string sql = "SELECT * FROM WORKFLOW.FN_CLAIM_SCHEDULE(@P_HUB, @P_LEASE_DURATION)";

		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_CLAIM_SCHEDULE, () => DataSource.ExecuteReaderFirstAsync(sql, record => Task.FromResult(ReadScheduleClaim(record)), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_LEASE_DURATION", leaseDuration);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="round"/> is <see langword="null"/>.</exception>
	async Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> IWorkflowScheduleStore.CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(round);

		// No claim of this store has a token that is not a UUID.
		if (!Guid.TryParse(round.LockToken, out Guid token))
		{
			return null;
		}

		const string sql = $"""
			CALL WORKFLOW.SP_COMPLETE_SCHEDULE_ROUND(@P_HUB, @P_SCHEDULE_ID, @P_LOCK_TOKEN, {START_PARAMETERS_SQL},
				@P_TERMINATION_INSTANCE_IDS, @P_TERMINATION_PAYLOADS, @P_TERMINATION_AVAILABLE_ATS, @P_NEXT_DUE_AT,
				@P_NEXT_ACTION_AT, @P_LAST_DUE_AT, @P_BUFFERED_DUE_AT, @P_MISSED_INCREMENT, @P_SKIPPED_INCREMENT, @P_LAST_ERROR,
				NULL, @P_CHANGE_PAYLOADS, @P_FAIRNESS_KEYS)
			""";

		string[] workTargets =
		[
			.. round.Starts.Select(static start => start.InstanceId)
				.Concat(round.Terminations.Select(static termination => termination.TargetInstanceId))
				.Distinct(StringComparer.Ordinal),
		];

		return await StartScheduleInstancesAsync(StoreMetrics.OPERATION_COMPLETE_SCHEDULE_ROUND, sql, round.Starts, workTargets, parameters =>
		{
			parameters.AddWithValue("P_SCHEDULE_ID", round.ScheduleId);
			parameters.AddWithValue("P_LOCK_TOKEN", token);
			parameters.Add(TextArrayParameter("P_TERMINATION_INSTANCE_IDS", round.Terminations.Select(static message => message.TargetInstanceId)));
			parameters.Add(TextArrayParameter("P_TERMINATION_PAYLOADS", round.Terminations.Select(static message => message.Payload)));
			parameters.Add(TimestampArrayParameter("P_TERMINATION_AVAILABLE_ATS", round.Terminations.Select(static message => message.AvailableAt)));
			parameters.AddWithValue("P_NEXT_DUE_AT", (object?)AsUtc(round.NextDueAt) ?? DBNull.Value);
			parameters.AddWithValue("P_NEXT_ACTION_AT", (object?)AsUtc(round.NextActionAt) ?? DBNull.Value);
			parameters.AddWithValue("P_LAST_DUE_AT", (object?)AsUtc(round.LastDueAt) ?? DBNull.Value);
			parameters.AddWithValue("P_BUFFERED_DUE_AT", (object?)AsUtc(round.BufferedDueAt) ?? DBNull.Value);
			parameters.AddWithValue("P_MISSED_INCREMENT", round.MissedIncrement);
			parameters.AddWithValue("P_SKIPPED_INCREMENT", round.SkippedIncrement);
			parameters.AddWithValue("P_LAST_ERROR", (object?)round.LastError ?? DBNull.Value);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="scheduleId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="requests"/> is <see langword="null"/>.</exception>
	async Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> IWorkflowScheduleStore.StartScheduledAsync(string scheduleId, long expectedRevision, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(scheduleId);
		ArgumentNullException.ThrowIfNull(requests);

		const string sql = $"""
			CALL WORKFLOW.SP_START_SCHEDULED(@P_HUB, @P_SCHEDULE_ID, {START_PARAMETERS_SQL}, NULL, @P_CHANGE_PAYLOADS, @P_EXPECTED_REVISION, @P_FAIRNESS_KEYS)
			""";

		string[] workTargets = [.. requests.Select(static request => request.InstanceId).Distinct(StringComparer.Ordinal)];
		// No statuses: the hub has no schedule with this id, and nothing was started.
		return await StartScheduleInstancesAsync(StoreMetrics.OPERATION_START_SCHEDULED, sql, requests, workTargets, parameters =>
		{
			parameters.AddWithValue("P_SCHEDULE_ID", scheduleId);
			parameters.AddWithValue("P_EXPECTED_REVISION", expectedRevision);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Calls a routine that creates the instances of a schedule, and signals what it committed.</summary>
	/// <param name="operation">The <see cref="StoreMetrics"/> operation to time.</param>
	/// <param name="sql">The call, whose result is the outcome of each start and the change payloads.</param>
	/// <param name="starts">The instances to create.</param>
	/// <param name="workTargets">The instances the call may make work for.</param>
	/// <param name="configure">Adds the parameters of the routine that are not those of the starts.</param>
	/// <param name="cancellationToken">A token to observe while calling.</param>
	/// <returns>A task that returns the outcome by instance id, or <see langword="null"/> when the routine refused the call and changed nothing.</returns>
	private async Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> StartScheduleInstancesAsync(
		string operation,
		string sql,
		IReadOnlyList<CreateWorkflowRequest> starts,
		string[] workTargets,
		Action<NpgsqlParameterCollection> configure,
		CancellationToken cancellationToken)
	{
		ScheduleStartOutcome? outcome = null;
		await ExecuteWritePathAsync(operation, async () => outcome = await ExecuteSignalingAsync(workTargets, () => DataSource.ExecuteReaderFirstAsync(
			sql,
			static record => Task.FromResult(new ScheduleStartOutcome(
				record.IsDBNull(0) ? null : record.GetFieldValue<string[]>(0),
				record.IsDBNull(1) ? [] : record.GetFieldValue<string[]>(1))),
			parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				AddStartParameters(parameters, starts);
				configure(parameters);
				parameters.Add(TextArrayParameter("P_CHANGE_PAYLOADS", []));
				parameters.Add(NullableTextArrayParameter("P_FAIRNESS_KEYS", starts.Select(static start => start.FairnessKey)));
			},
			cancellationToken: cancellationToken)).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

		if (outcome?.Statuses is not { } statuses)
		{
			return null;
		}

		EnqueueSignals(workTargets, outcome.ChangePayloads);

		Dictionary<string, WorkflowScheduleStartStatus> byInstance = new(StringComparer.Ordinal);
		for (int i = 0; i < statuses.Length; i++)
		{
			byInstance[starts[i].InstanceId] = Enum.Parse<WorkflowScheduleStartStatus>(statuses[i]);
		}

		return byInstance;
	}

	private static void AddStartParameters(NpgsqlParameterCollection parameters, IReadOnlyList<CreateWorkflowRequest> starts)
	{
		parameters.Add(TextArrayParameter("P_INSTANCE_IDS", starts.Select(static start => start.InstanceId)));
		parameters.Add(TextArrayParameter("P_EXECUTION_IDS", starts.Select(static start => start.ExecutionId)));
		parameters.Add(TimestampArrayParameter("P_EXECUTION_CREATED_ATS", starts.Select(static start => (DateTime?)start.ExecutionCreatedAt)));
		parameters.Add(TextArrayParameter("P_NAMES", starts.Select(static start => start.Name)));
		parameters.Add(TextArrayParameter("P_VERSIONS", starts.Select(static start => start.Version)));
		parameters.Add(TextArrayParameter("P_START_PAYLOADS", starts.Select(static start => start.StartMessagePayload)));
		parameters.Add(new NpgsqlParameter("P_TAGS", NpgsqlDbType.Array | NpgsqlDbType.Jsonb) { Value = starts.Select(static start => SerializeSnapshotTags(start.Tags)).ToArray() });
		parameters.Add(TimestampArrayParameter("P_SCHEDULED_START_TIMES", starts.Select(static start => start.ScheduledStartTime)));
		parameters.Add(BooleanArrayParameter("P_IS_HIDDEN", starts.Select(static start => start.IsHidden)));
	}

	private void AddDefinitionParameters(NpgsqlParameterCollection parameters, WorkflowScheduleDefinition definition)
	{
		// An empty set of tags is kept apart from none, so that a definition reads back as it was given.
		string? tags = definition.Tags is null
			? null
			: JsonSerializer.Serialize(new Dictionary<string, string>(definition.Tags), WorkflowJsonSerializerContext.Default.DictionaryStringString);

		parameters.AddWithValue("P_HUB", HubName);
		parameters.AddWithValue("P_SCHEDULE_ID", definition.Id);
		parameters.AddWithValue("P_WORKFLOW_NAME", definition.WorkflowName);
		parameters.AddWithValue("P_WORKFLOW_VERSION", (object?)definition.WorkflowVersion ?? DBNull.Value);
		parameters.AddWithValue("P_INPUT", (object?)definition.Input ?? DBNull.Value);
		parameters.AddWithValue("P_TAGS", NpgsqlDbType.Jsonb, (object?)tags ?? DBNull.Value);
		parameters.AddWithValue("P_IS_HIDDEN", definition.IsHidden);
		parameters.AddWithValue("P_CRON", (object?)definition.Cron ?? DBNull.Value);
		parameters.AddWithValue("P_INTERVAL", NpgsqlDbType.Interval, definition.Interval is { } interval ? interval : DBNull.Value);
		parameters.AddWithValue("P_TIME_ZONE_ID", definition.TimeZoneId);
		parameters.AddWithValue("P_START_AT", definition.StartAt is { } startAt ? AsUtc(startAt) : DBNull.Value);
		parameters.AddWithValue("P_END_AT", definition.EndAt is { } endAt ? AsUtc(endAt) : DBNull.Value);
		parameters.AddWithValue("P_OVERLAP", definition.Overlap.ToString());
		parameters.AddWithValue("P_CATCH_UP_WINDOW", definition.CatchUpWindow);
		parameters.AddWithValue("P_NOTE", (object?)definition.Note ?? DBNull.Value);
		parameters.AddWithValue("P_FAIRNESS_KEY", NpgsqlDbType.Text, (object?)definition.FairnessKey ?? DBNull.Value);
	}

	private async Task<WorkflowSchedule?> ReadOneScheduleAsync(string operation, string sql, Action<NpgsqlParameterCollection> configure, CancellationToken cancellationToken)
	{
		try
		{
			return await Metrics.RecordCommandAsync(operation, () => DataSource.ExecuteReaderFirstAsync(
				sql, static record => Task.FromResult(ReadSchedule(record)), parameterConfigurator: configure, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	private static WorkflowScheduleClaim ReadScheduleClaim(IPostgreSqlRecord record) => new()
	{
		Schedule = ReadSchedule(record),
		LockToken = record.GetFieldValue<Guid>(record.GetOrdinal("lock_token")).ToString(),
		Now = record.GetFieldValue<DateTime>(record.GetOrdinal("claimed_at")),
		RunningInstanceIds = record.GetFieldValue<string[]>(record.GetOrdinal("running_instance_ids")),
	};

	private static WorkflowSchedule ReadSchedule(IPostgreSqlRecord record)
	{
		string? tags = ReadOptionalText(record, "tags");

		return new WorkflowSchedule
		{
			Definition = new WorkflowScheduleDefinition
			{
				Id = record.GetFieldValue<string>(record.GetOrdinal("schedule_id")),
				WorkflowName = record.GetFieldValue<string>(record.GetOrdinal("workflow_name")),
				WorkflowVersion = ReadOptionalText(record, "workflow_version"),
				Input = ReadOptionalText(record, "input"),
				Tags = tags is null ? null : DeserializeTags(tags),
				IsHidden = record.GetFieldValue<bool>(record.GetOrdinal("is_hidden")),
				Cron = ReadOptionalText(record, "cron"),
				Interval = ReadOptionalValue<TimeSpan>(record, "run_interval"),
				TimeZoneId = record.GetFieldValue<string>(record.GetOrdinal("time_zone_id")),
				StartAt = ReadOptionalValue<DateTime>(record, "start_at"),
				EndAt = ReadOptionalValue<DateTime>(record, "end_at"),
				Overlap = Enum.Parse<WorkflowScheduleOverlapPolicy>(record.GetFieldValue<string>(record.GetOrdinal("overlap"))),
				CatchUpWindow = record.GetFieldValue<TimeSpan>(record.GetOrdinal("catch_up_window")),
				Note = ReadOptionalText(record, "note"),
				FairnessKey = ReadOptionalText(record, "fairness_key"),
			},
			Paused = record.GetFieldValue<bool>(record.GetOrdinal("paused")),
			Revision = record.GetFieldValue<long>(record.GetOrdinal("revision")),
			NextDueAt = ReadOptionalValue<DateTime>(record, "next_due_at"),
			LastDueAt = ReadOptionalValue<DateTime>(record, "last_due_at"),
			RecentInstanceIds = record.GetFieldValue<string[]>(record.GetOrdinal("recent_instance_ids")),
			BufferedDueAt = ReadOptionalValue<DateTime>(record, "buffered_due_at"),
			MissedCount = record.GetFieldValue<long>(record.GetOrdinal("missed_count")),
			SkippedCount = record.GetFieldValue<long>(record.GetOrdinal("skipped_count")),
			LastError = ReadOptionalText(record, "last_error"),
			CreatedAt = record.GetFieldValue<DateTime>(record.GetOrdinal("created_at")),
			CreatedBy = ReadOptionalText(record, "created_by"),
			UpdatedAt = record.GetFieldValue<DateTime>(record.GetOrdinal("updated_at")),
			UpdatedBy = ReadOptionalText(record, "updated_by"),
		};
	}

	private static string? ReadOptionalText(IPostgreSqlRecord record, string column)
	{
		int ordinal = record.GetOrdinal(column);
		return record.IsDBNull(ordinal) ? null : record.GetFieldValue<string>(ordinal);
	}

	private static TValue? ReadOptionalValue<TValue>(IPostgreSqlRecord record, string column)
		where TValue : struct
	{
		int ordinal = record.GetOrdinal(column);
		return record.IsDBNull(ordinal) ? null : record.GetFieldValue<TValue>(ordinal);
	}

	/// <summary>What a routine that starts scheduled instances returned.</summary>
	/// <param name="Statuses">The name of each <see cref="WorkflowScheduleStartStatus"/>, or <see langword="null"/> when nothing was applied.</param>
	/// <param name="ChangePayloads">The change payloads of what was written.</param>
	private sealed record ScheduleStartOutcome(string[]? Statuses, string[] ChangePayloads);
}
