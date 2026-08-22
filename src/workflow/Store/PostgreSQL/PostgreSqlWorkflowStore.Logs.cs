// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>This provider's <see cref="IWorkflowLogStore"/> surface, over <c>SP_APPEND_LOGS</c> and <c>FN_GET_LOGS</c>.</summary>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowLogStore
{
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="request"/>, or its entries, is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The instance id or the execution id of <paramref name="request"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A limit of <paramref name="request"/> is zero or negative.</exception>
	async Task IWorkflowLogStore.AppendLogsAsync(WorkflowLogAppendRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.InstanceId, nameof(request));
		ArgumentException.ThrowIfNullOrWhiteSpace(request.ExecutionId, nameof(request));
		ArgumentNullException.ThrowIfNull(request.Entries, nameof(request));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.MaxEntryBytes, nameof(request));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.MaxEntriesPerExecution, nameof(request));

		if (request.Entries.Count == 0)
		{
			return;
		}

		// One beyond the limit is enough to have the marker written, so no more than that is sent.
		int sent = (int)Math.Min(request.Entries.Count, request.MaxEntriesPerExecution + 1L);
		WorkflowLogEntry[] entries = [.. request.Entries.Take(sent).Select(entry => WorkflowLogLimits.Fit(entry, request.MaxEntryBytes))];
		WorkflowLogEntry marker = WorkflowLogLimits.LimitReached(request.MaxEntriesPerExecution, TimeProvider.GetUtcNow().UtcDateTime);

		const string sql = """
			CALL WORKFLOW.SP_APPEND_LOGS(
				@P_HUB, @P_INSTANCE_ID, @P_EXECUTION_ID, @P_MAX_ENTRIES, @P_LOGGED_ATS, @P_LOG_LEVELS, @P_TASK_IDS,
				@P_STEP_NAMES, @P_CATEGORIES, @P_EVENT_IDS, @P_EVENT_NAMES, @P_MESSAGES, @P_EXCEPTIONS,
				@P_LIMIT_LOG_LEVEL, @P_LIMIT_CATEGORY, @P_LIMIT_EVENT_NAME, @P_LIMIT_MESSAGE)
			""";

		try
		{
			await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_APPEND_LOGS, () => DataSource.ExecuteNonQueryAsync(sql, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", request.InstanceId);
				parameters.AddWithValue("P_EXECUTION_ID", request.ExecutionId);
				parameters.AddWithValue("P_MAX_ENTRIES", request.MaxEntriesPerExecution);
				parameters.Add(new NpgsqlParameter("P_LOGGED_ATS", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz) { Value = entries.Select(entry => AsUtc(entry.Timestamp)).ToArray() });
				parameters.Add(new NpgsqlParameter("P_LOG_LEVELS", NpgsqlDbType.Array | NpgsqlDbType.Smallint) { Value = entries.Select(entry => (short)entry.Level).ToArray() });
				parameters.Add(new NpgsqlParameter("P_TASK_IDS", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = entries.Select(entry => entry.TaskId).ToArray() });
				parameters.Add(NullableTextArrayParameter("P_STEP_NAMES", entries.Select(entry => entry.StepName)));
				parameters.Add(TextArrayParameter("P_CATEGORIES", entries.Select(entry => entry.Category)));
				parameters.Add(IntegerArrayParameter("P_EVENT_IDS", entries.Select(entry => entry.EventId)));
				parameters.Add(NullableTextArrayParameter("P_EVENT_NAMES", entries.Select(entry => entry.EventName)));
				parameters.Add(TextArrayParameter("P_MESSAGES", entries.Select(entry => entry.Message)));
				parameters.Add(NullableTextArrayParameter("P_EXCEPTIONS", entries.Select(entry => entry.ExceptionText)));
				parameters.AddWithValue("P_LIMIT_LOG_LEVEL", NpgsqlDbType.Smallint, (short)marker.Level);
				parameters.AddWithValue("P_LIMIT_CATEGORY", marker.Category);
				parameters.AddWithValue("P_LIMIT_EVENT_NAME", marker.EventName!);
				parameters.AddWithValue("P_LIMIT_MESSAGE", marker.Message);
			}, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The instance id or the execution id of <paramref name="query"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The page size of <paramref name="query"/> is zero or negative.</exception>
	async Task<IReadOnlyList<WorkflowLogEntry>?> IWorkflowLogStore.GetLogsAsync(WorkflowLogQuery query, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentException.ThrowIfNullOrWhiteSpace(query.InstanceId, nameof(query));
		ArgumentException.ThrowIfNullOrWhiteSpace(query.ExecutionId, nameof(query));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.PageSize, nameof(query));

		const string sql = """
			SELECT * FROM WORKFLOW.FN_GET_LOGS(
				@P_HUB, @P_INSTANCE_ID, @P_EXECUTION_ID, @P_AFTER_SEQUENCE, @P_TASK_ID, @P_MINIMUM_LEVEL, @P_PAGE_SIZE)
			""";

		long start = Stopwatch.GetTimestamp();
		try
		{
			List<WorkflowLogEntry> results = [];
			await foreach (WorkflowLogEntry entry in DataSource.ExecuteReaderStreamAsync(sql, record => Task.FromResult(ReadLogEntry(record)), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", query.InstanceId);
				parameters.AddWithValue("P_EXECUTION_ID", query.ExecutionId);
				parameters.AddWithValue("P_AFTER_SEQUENCE", NpgsqlDbType.Bigint, (object?)query.AfterSequence ?? DBNull.Value);
				parameters.AddWithValue("P_TASK_ID", NpgsqlDbType.Integer, (object?)query.TaskId ?? DBNull.Value);
				parameters.AddWithValue("P_MINIMUM_LEVEL", NpgsqlDbType.Smallint, (short)query.MinimumLevel);
				parameters.AddWithValue("P_PAGE_SIZE", Math.Min(query.PageSize, Options.MaxPageSize));
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(entry);
			}

			return results;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_GET_LOGS, start);
		}
	}

	/// <summary>Reads one row of <c>FN_GET_LOGS</c>.</summary>
	/// <param name="record">The current row.</param>
	/// <returns>The log entry.</returns>
	private static WorkflowLogEntry ReadLogEntry(IPostgreSqlRecord record)
	{
		int taskId = record.GetOrdinal("task_id");
		int stepName = record.GetOrdinal("step_name");
		int eventName = record.GetOrdinal("event_name");
		int exceptionText = record.GetOrdinal("exception_text");

		return new WorkflowLogEntry
		{
			SequenceNumber = record.GetFieldValue<long>(record.GetOrdinal("sequence_number")),
			Timestamp = record.GetFieldValue<DateTime>(record.GetOrdinal("logged_at")),
			Level = (WorkflowLogLevel)record.GetFieldValue<short>(record.GetOrdinal("log_level")),
			TaskId = record.IsDBNull(taskId) ? null : record.GetFieldValue<int>(taskId),
			StepName = record.IsDBNull(stepName) ? null : record.GetFieldValue<string>(stepName),
			Category = record.GetFieldValue<string>(record.GetOrdinal("category")),
			EventId = record.GetFieldValue<int>(record.GetOrdinal("event_id")),
			EventName = record.IsDBNull(eventName) ? null : record.GetFieldValue<string>(eventName),
			Message = record.GetFieldValue<string>(record.GetOrdinal("message_text")),
			ExceptionText = record.IsDBNull(exceptionText) ? null : record.GetFieldValue<string>(exceptionText),
		};
	}
}
