// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowStateStore"/> surface: the read half of the engine's store SPI.
/// </summary>
/// <remarks>
/// Nothing here is a translation layer over another contract — these members call the schema's routines directly,
/// with no provider adapter in between. The transport and atomic half is on
/// <see cref="PostgreSqlWorkflowStore"/>, which extends this class.
/// <para>
/// Every member is implemented <strong>explicitly</strong>, so the SPI surface stays confined to this file and no
/// caller can reach a store operation except through the interface it is declared on.
/// </para>
/// <para>
/// <strong>Declares <see cref="IWorkflowNameFilteringStore"/> for every facet this class and <see cref="PostgreSqlWorkflowStore"/>
/// implement.</strong> The routines behind the query, count, trend, approval, entity, cleanup and purge requests all take the name
/// patterns of their request. Reads keyed by an instance id or by a name, such as the state of one instance, its child
/// workflows, its executions, the recent runs of one name or the backlog of one entity, take no patterns: a caller checks the name
/// of what it asks for before the call. The marker is on this base class, so the full store, which inherits it, and a bare state
/// store both carry it, and whichever one a caller asks answers for the facets it exposes.
/// </para>
/// </remarks>
internal partial class PostgreSqlWorkflowStateStore : IWorkflowStateStore, IWorkflowNameFilteringStore
{
	/// <summary>The serializer used to read stored failure details back into the engine's own type.</summary>
	/// <remarks>
	/// The engine's fixed JSON serializer, not a provider-local one and not the host's <see cref="IPayloadSerializer"/>:
	/// what is in the column was written by the engine in its own wire format, and a provider that parsed it with its
	/// own configuration would be guessing at a format it does not own.
	/// </remarks>
	private protected static readonly JsonPayloadSerializer _failurePayloadSerializer = JsonPayloadSerializer.Default;

	/// <inheritdoc />
	async Task<WorkflowSnapshot?> IWorkflowStateStore.GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		const string sql = "SELECT * FROM WORKFLOW.FN_GET_WORKFLOW_STATE(@P_HUB, @P_INSTANCE_ID, @P_EXECUTION_ID)";

		long start = Stopwatch.GetTimestamp();
		try
		{
			return await DataSource.ExecuteReaderFirstAsync(sql, ReadFullSnapshotAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", instanceId);
				parameters.AddWithValue("P_EXECUTION_ID", (object?)executionId ?? DBNull.Value);
			}, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_GET_WORKFLOW_STATE, start);
		}
	}

	/// <inheritdoc />
	/// <remarks>Most recent execution first, which is the order <c>FN_GET_ALL_EXECUTION_STATES</c> returns. It returns the newest 1000 at most.</remarks>
	async Task<IReadOnlyList<WorkflowSnapshot>> IWorkflowStateStore.GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		const string sql = "SELECT * FROM WORKFLOW.FN_GET_ALL_EXECUTION_STATES(@P_HUB, @P_INSTANCE_ID)";

		long start = Stopwatch.GetTimestamp();
		try
		{
			List<WorkflowSnapshot> results = [];
			await foreach (WorkflowSnapshot snapshot in DataSource.ExecuteReaderStreamAsync(sql, ReadFullSnapshotAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", instanceId);
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(snapshot);
			}

			return results;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_GET_ALL_EXECUTION_STATES, start);
		}
	}

	/// <inheritdoc />
	async Task<IReadOnlyList<WorkflowHistoryEnvelope>> IWorkflowStateStore.GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(executionId);

		const string sql = "SELECT * FROM WORKFLOW.FN_GET_HISTORY(@P_HUB, @P_INSTANCE_ID, @P_EXECUTION_ID)";

		long start = Stopwatch.GetTimestamp();
		try
		{
			List<WorkflowHistoryEnvelope> results = [];
			await foreach (WorkflowHistoryEnvelope envelope in DataSource.ExecuteReaderStreamAsync(sql, ReadHistoryEnvelopeAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", instanceId);
				parameters.AddWithValue("P_EXECUTION_ID", executionId);
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(envelope);
			}

			return results;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_GET_HISTORY_EVENTS, start);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ContinuationTokenMismatchException">The continuation token was issued for the other sort order.</exception>
	/// <remarks>
	/// <c>FN_QUERY_WORKFLOWS</c> returns summary columns only, so
	/// <see cref="WorkflowQuery.FetchInputsAndOutputs"/> is accepted and has no effect against this provider —
	/// a provider limitation, deliberately not pushed into the contract.
	/// </remarks>
	async Task<WorkflowQueryResult> IWorkflowStateStore.QueryAsync(WorkflowQuery query, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(query);

		ContinuationTokenPayload? cursor = DecodeContinuationToken(query.ContinuationToken);
		if (cursor is { } position && position.Descending != query.SortDescending)
		{
			throw new ContinuationTokenMismatchException(
				"The continuation token was issued for the other sort order. Repeat the order that produced it, or start again without a token.");
		}

		int pageSize = Math.Min(query.PageSize > 0 ? query.PageSize : 100, Options.MaxPageSize);

		const string sql = """
			SELECT * FROM WORKFLOW.FN_QUERY_WORKFLOWS(
				@P_HUB, @P_NAME_PREFIX, @P_INSTANCE_ID_PREFIX, @P_RUN_STATUSES,
				@P_CREATED_TIME_FROM, @P_CREATED_TIME_TO, @P_COMPLETED_TIME_FROM, @P_COMPLETED_TIME_TO,
				@P_TAGS::JSONB, @P_EXCLUDE_ENTITIES, @P_INCLUDE_PREVIOUS_EXECUTIONS, @P_PAGE_SIZE,
				@P_CONTINUATION_CREATED_AT, @P_CONTINUATION_INSTANCE_ID, @P_CONTINUATION_EXECUTION_ID, @P_SORT_DESCENDING, @P_INCLUDE_HIDDEN,
				@P_NAME_PATTERNS)
			""";

		long start = Stopwatch.GetTimestamp();
		try
		{
			List<WorkflowSnapshot> results = [];
			await foreach (WorkflowSnapshot snapshot in DataSource.ExecuteReaderStreamAsync(sql, ReadSummarySnapshotAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_NAME_PREFIX", (object?)query.NamePrefix ?? DBNull.Value);
				parameters.AddWithValue("P_INSTANCE_ID_PREFIX", (object?)query.InstanceIdPrefix ?? DBNull.Value);
				parameters.Add(WorkflowStatusArrayParameter("P_RUN_STATUSES", query.RuntimeStatus));
				parameters.AddWithValue("P_CREATED_TIME_FROM", (object?)AsUtc(query.CreatedTimeFrom) ?? DBNull.Value);
				parameters.AddWithValue("P_CREATED_TIME_TO", (object?)AsUtc(query.CreatedTimeTo) ?? DBNull.Value);
				parameters.AddWithValue("P_COMPLETED_TIME_FROM", (object?)AsUtc(query.CompletedTimeFrom) ?? DBNull.Value);
				parameters.AddWithValue("P_COMPLETED_TIME_TO", (object?)AsUtc(query.CompletedTimeTo) ?? DBNull.Value);
				parameters.AddWithValue("P_TAGS", NpgsqlDbType.Text, (object?)SerializeQueryTags(query.Tags) ?? DBNull.Value);
				parameters.AddWithValue("P_EXCLUDE_ENTITIES", query.ExcludeEntities);
				parameters.AddWithValue("P_INCLUDE_PREVIOUS_EXECUTIONS", query.IncludePreviousExecutions);
				parameters.AddWithValue("P_PAGE_SIZE", pageSize);
				parameters.AddWithValue("P_CONTINUATION_CREATED_AT", (object?)AsUtc(cursor?.ExecutionCreatedAt) ?? DBNull.Value);
				parameters.AddWithValue("P_CONTINUATION_INSTANCE_ID", (object?)cursor?.InstanceId ?? DBNull.Value);
				parameters.AddWithValue("P_CONTINUATION_EXECUTION_ID", NpgsqlDbType.Text, (object?)cursor?.ExecutionId ?? DBNull.Value);
				parameters.AddWithValue("P_SORT_DESCENDING", query.SortDescending);
				parameters.AddWithValue("P_INCLUDE_HIDDEN", query.IncludeHidden);
				parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", query.AllowedNamePatterns));
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(snapshot);
			}

			// A full page is not proof there is another one, only that exhaustion has not been proven — which is
			// exactly what a non-null continuation token is documented to mean.
			string? nextToken = results.Count == pageSize
				? EncodeContinuationToken(results[^1].CreatedTime, results[^1].Instance.InstanceId, query.SortDescending, results[^1].Instance.ExecutionId)
				: null;

			return new WorkflowQueryResult { Instances = results, ContinuationToken = nextToken };
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_QUERY, start);
		}
	}

	/// <inheritdoc />
	async Task<WorkflowPurgeResult> IWorkflowStateStore.PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(filter);

		const string sql = """
			CALL WORKFLOW.SP_PURGE_INSTANCES(@P_HUB, @P_CREATED_TIME_FROM, @P_CREATED_TIME_TO,
				@P_RUN_STATUSES, @P_LIMIT, @P_INSTANCE_IDS, @P_COMPLETED_TIME_TO, 0, @P_NAME_PATTERNS)
			""";

		long start = Stopwatch.GetTimestamp();
		try
		{
			int deletedCount = await DataSource.ExecuteReaderFirstAsync(
				sql,
				record => Task.FromResult(record.GetFieldValue<int>(0)),
				parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_HUB", HubName);
					parameters.AddWithValue("P_CREATED_TIME_FROM", AsUtc(filter.CreatedTimeFrom));
					parameters.AddWithValue("P_CREATED_TIME_TO", (object?)AsUtc(filter.CreatedTimeTo) ?? DBNull.Value);
					parameters.Add(WorkflowStatusArrayParameter("P_RUN_STATUSES", filter.RuntimeStatus));
					parameters.AddWithValue("P_LIMIT", (object?)filter.Limit ?? DBNull.Value);
					// NULL only when unset: the procedure reads NULL as "every match", while an empty array matches
					// nothing, which is what a filter that names no instance asks for.
					parameters.AddWithValue(
						"P_INSTANCE_IDS",
						filter.InstanceIds is { } ids ? ids.ToArray() : (object)DBNull.Value);
					parameters.AddWithValue("P_COMPLETED_TIME_TO", (object?)AsUtc(filter.CompletedTimeTo) ?? DBNull.Value);
					parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", filter.AllowedNamePatterns));
				},
				cancellationToken: cancellationToken).ConfigureAwait(false);

			return new WorkflowPurgeResult(deletedCount);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_PURGE, start);
		}
	}

	/// <inheritdoc/>
	async Task<WorkflowCountResult> IWorkflowStateStore.CountAsync(WorkflowQuery query, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(query);

		// PageSize and ContinuationToken are deliberately not passed. They describe a page, not a filter, and a
		// count bounded by a page size would return the size of the page instead of the size of the result set --
		// the one number a caller cannot obtain any other way.
		const string sql = """
			SELECT * FROM WORKFLOW.FN_COUNT_WORKFLOWS(
				@P_HUB, @P_NAME_PREFIX, @P_INSTANCE_ID_PREFIX, @P_RUN_STATUSES,
				@P_CREATED_TIME_FROM, @P_CREATED_TIME_TO, @P_COMPLETED_TIME_FROM, @P_COMPLETED_TIME_TO,
				@P_TAGS::JSONB, @P_EXCLUDE_ENTITIES, @P_INCLUDE_PREVIOUS_EXECUTIONS, @P_INCLUDE_HIDDEN, @P_NAME_PATTERNS)
			""";

		long start = Stopwatch.GetTimestamp();
		try
		{
			Dictionary<WorkflowStatus, long> counts = [];
			await foreach ((WorkflowStatus Status, long Count) row in DataSource.ExecuteReaderStreamAsync(
				sql,
				record => Task.FromResult((
					Enum.Parse<WorkflowStatus>(record.GetFieldValue<string>(record.GetOrdinal("run_status"))),
					record.GetFieldValue<long>(record.GetOrdinal("status_count")))),
				parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_HUB", HubName);
					parameters.AddWithValue("P_NAME_PREFIX", (object?)query.NamePrefix ?? DBNull.Value);
					parameters.AddWithValue("P_INSTANCE_ID_PREFIX", (object?)query.InstanceIdPrefix ?? DBNull.Value);
					parameters.Add(WorkflowStatusArrayParameter("P_RUN_STATUSES", query.RuntimeStatus));
					parameters.AddWithValue("P_CREATED_TIME_FROM", (object?)AsUtc(query.CreatedTimeFrom) ?? DBNull.Value);
					parameters.AddWithValue("P_CREATED_TIME_TO", (object?)AsUtc(query.CreatedTimeTo) ?? DBNull.Value);
					parameters.AddWithValue("P_COMPLETED_TIME_FROM", (object?)AsUtc(query.CompletedTimeFrom) ?? DBNull.Value);
					parameters.AddWithValue("P_COMPLETED_TIME_TO", (object?)AsUtc(query.CompletedTimeTo) ?? DBNull.Value);
					parameters.AddWithValue("P_TAGS", NpgsqlDbType.Text, (object?)SerializeQueryTags(query.Tags) ?? DBNull.Value);
					parameters.AddWithValue("P_EXCLUDE_ENTITIES", query.ExcludeEntities);
					parameters.AddWithValue("P_INCLUDE_PREVIOUS_EXECUTIONS", query.IncludePreviousExecutions);
					parameters.AddWithValue("P_INCLUDE_HIDDEN", query.IncludeHidden);
					parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", query.AllowedNamePatterns));
				},
				cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				counts[row.Status] = row.Count;
			}

			return new WorkflowCountResult { CountsByStatus = counts };
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_COUNT, start);
		}
	}

	/// <summary>Normalizes a timestamp to UTC before it reaches a <c>TIMESTAMPTZ</c> parameter.</summary>
	/// <param name="value">The caller-supplied instant.</param>
	/// <returns>The same instant with <see cref="DateTimeKind.Utc"/>.</returns>
	/// <remarks>
	/// Npgsql infers the wire type from <see cref="DateTime.Kind"/>: <see cref="DateTimeKind.Utc"/> sends
	/// <c>timestamptz</c>, anything else sends a plain <c>timestamp</c> that PostgreSQL then casts using the
	/// session time zone. A timestamp deserialized from JSON without an offset is <see cref="DateTimeKind.Unspecified"/>,
	/// so every filter arriving over HTTP hits that path -- and the resulting window silently shifts by the
	/// server's offset. On a purge that means deleting a different set of instances than the caller asked for.
	/// </remarks>
	private protected static DateTime AsUtc(DateTime value) => value.Kind switch
	{
		DateTimeKind.Utc => value,
		DateTimeKind.Local => value.ToUniversalTime(),
		_ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
	};

	/// <summary>Normalizes an optional timestamp to UTC.</summary>
	/// <param name="value">The caller-supplied instant, or <see langword="null"/>.</param>
	/// <returns>The normalized instant, or <see langword="null"/>.</returns>
	private protected static DateTime? AsUtc(DateTime? value) => value is { } instant ? AsUtc(instant) : null;

	/// <inheritdoc cref="PostgreSqlExceptions.Translate(Exception)" />
	private protected static WorkflowStoreException TranslateToWorkflowStoreException(Exception exception) => PostgreSqlExceptions.Translate(exception);

	/// <summary>Builds the runtime-status array parameter, sending an empty or absent list as SQL <c>NULL</c>.</summary>
	/// <remarks>
	/// <c>NULL</c> is every routine's "no filter" convention, so an empty status list means <em>unfiltered</em>
	/// rather than <em>nothing</em> — stated on <see cref="WorkflowPurgeFilter"/> because a purge is where that
	/// distinction is destructive.
	/// </remarks>
	/// <summary>Builds the <c>TEXT[]</c> parameter of the name patterns a routine filters by.</summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="patterns">The allowed name patterns: <see langword="null"/> means no restriction, and an empty list selects nothing.</param>
	/// <returns>The configured parameter: <c>ARRAY['*']</c> for <see langword="null"/>, otherwise the patterns as they are.</returns>
	internal static NpgsqlParameter NamePatternsParameter(string name, IReadOnlyList<string>? patterns) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = patterns is null ? new[] { "*" } : patterns.ToArray() };

	private static NpgsqlParameter WorkflowStatusArrayParameter(string name, IReadOnlyList<WorkflowStatus>? statuses)
	{
		string[]? values = statuses is { Count: > 0 } ? [.. statuses.Select(status => status.ToString())] : null;

		return new NpgsqlParameter(name, NpgsqlDbType.Array | NpgsqlDbType.Text)
		{
			Value = (object?)values ?? DBNull.Value,
		};
	}

	private static string? SerializeQueryTags(IReadOnlyDictionary<string, string>? tags)
		=> tags is { Count: > 0 } ? SerializeTags(new Dictionary<string, string>(tags)) : null;

	/// <summary>Reads a full execution-state row into a <see cref="WorkflowSnapshot"/>.</summary>
	private static async Task<WorkflowSnapshot> ReadFullSnapshotAsync(IPostgreSqlRecord record)
	{
		FailureDetails? failureDetails = await ReadNullableStringAsync(record, "failure_details").ConfigureAwait(false) is { } failureJson
			? (FailureDetails?)_failurePayloadSerializer.Deserialize(failureJson, typeof(FailureDetails))
			: null;

		return new WorkflowSnapshot
		{
			Instance = new WorkflowInstanceId
			{
				InstanceId = record.GetFieldValue<string>(record.GetOrdinal("instance_id")),
				ExecutionId = record.GetFieldValue<string>(record.GetOrdinal("execution_id")),
			},
			Name = record.GetFieldValue<string>(record.GetOrdinal("name")),
			Version = record.GetFieldValue<string>(record.GetOrdinal("version")),
			Status = Enum.Parse<WorkflowStatus>(record.GetFieldValue<string>(record.GetOrdinal("run_status"))),
			Input = await ReadNullableStringAsync(record, "input").ConfigureAwait(false),
			Output = await ReadNullableStringAsync(record, "output").ConfigureAwait(false),
			CustomStatus = await ReadNullableStringAsync(record, "custom_status").ConfigureAwait(false),
			PendingEvents = await ReadNullableStringArrayAsync(record, "pending_events").ConfigureAwait(false),
			FailureDetails = failureDetails,
			Tags = DeserializeTags(await ReadNullableStringAsync(record, "tags").ConfigureAwait(false)),
			IsHidden = record.GetFieldValue<bool>(record.GetOrdinal("is_hidden")),
			Parent = await ReadParentWorkflowInfoAsync(record).ConfigureAwait(false),
			CreatedTime = record.GetFieldValue<DateTime>(record.GetOrdinal("execution_created_at")),
			LastUpdatedTime = record.GetFieldValue<DateTime>(record.GetOrdinal("last_updated_at")),

			// A real null for a still-running instance — the column is nullable and so is the property, so no
			// sentinel value is invented here.
			CompletedTime = await ReadNullableValueAsync<DateTime>(record, "completed_time").ConfigureAwait(false),
			ScheduledStartTime = await ReadNullableValueAsync<DateTime>(record, "scheduled_start_time").ConfigureAwait(false),
			Generation = await ReadNullableValueAsync<int>(record, "generation").ConfigureAwait(false),
			Size = await ReadNullableValueAsync<long>(record, "size_bytes").ConfigureAwait(false) ?? 0,
			CompressedSize = await ReadNullableValueAsync<long>(record, "compressed_size_bytes").ConfigureAwait(false) ?? 0,
			FairnessKey = await ReadNullableStringAsync(record, "fairness_key").ConfigureAwait(false),
		};
	}

	/// <summary>Reads a query summary row into a <see cref="WorkflowSnapshot"/>.</summary>
	/// <remarks>The routine selects summary columns only, so the payload fields are absent by design rather than lost.</remarks>
	private static async Task<WorkflowSnapshot> ReadSummarySnapshotAsync(IPostgreSqlRecord record) => new()
	{
		Instance = new WorkflowInstanceId
		{
			InstanceId = record.GetFieldValue<string>(record.GetOrdinal("instance_id")),
			ExecutionId = record.GetFieldValue<string>(record.GetOrdinal("execution_id")),
		},
		Name = record.GetFieldValue<string>(record.GetOrdinal("name")),
		Version = record.GetFieldValue<string>(record.GetOrdinal("version")),
		Status = Enum.Parse<WorkflowStatus>(record.GetFieldValue<string>(record.GetOrdinal("run_status"))),
		CustomStatus = await ReadNullableStringAsync(record, "custom_status").ConfigureAwait(false),
		Tags = DeserializeTags(await ReadNullableStringAsync(record, "tags").ConfigureAwait(false)),
		IsHidden = record.GetFieldValue<bool>(record.GetOrdinal("is_hidden")),
		Parent = await ReadParentWorkflowInfoAsync(record).ConfigureAwait(false),
		CreatedTime = record.GetFieldValue<DateTime>(record.GetOrdinal("execution_created_at")),
		LastUpdatedTime = record.GetFieldValue<DateTime>(record.GetOrdinal("last_updated_at")),
		CompletedTime = await ReadNullableValueAsync<DateTime>(record, "completed_time").ConfigureAwait(false),
		ScheduledStartTime = await ReadNullableValueAsync<DateTime>(record, "scheduled_start_time").ConfigureAwait(false),
	};

	private static Task<WorkflowHistoryEnvelope> ReadHistoryEnvelopeAsync(IPostgreSqlRecord record) =>
		Task.FromResult(new WorkflowHistoryEnvelope
		{
			SequenceNumber = record.GetFieldValue<long>(record.GetOrdinal("sequence_number")),
			Payload = record.GetFieldValue<string>(record.GetOrdinal("payload")),
		});

	/// <summary>Reconstructs parent linkage from the decomposed columns, or <see langword="null"/> for a top-level workflow.</summary>
	/// <remarks>
	/// The schema stores the parent's instance and execution linkage but not its name or version, which is why
	/// those stay null — nothing the schema ever persisted is lost.
	/// </remarks>
	private static async Task<ParentWorkflowInfo?> ReadParentWorkflowInfoAsync(IPostgreSqlRecord record)
	{
		string? parentInstanceId = await ReadNullableStringAsync(record, "parent_instance_id").ConfigureAwait(false);
		if (parentInstanceId is null)
		{
			return null;
		}

		return new ParentWorkflowInfo
		{
			Instance = new WorkflowInstanceId
			{
				InstanceId = parentInstanceId,
				ExecutionId = await ReadNullableStringAsync(record, "parent_execution_id").ConfigureAwait(false),
			},
			TaskScheduleId = await ReadNullableValueAsync<int>(record, "parent_task_scheduled_id").ConfigureAwait(false) ?? 0,
		};
	}

	/// <summary>Reads a nullable value-typed column by name.</summary>
	private static async Task<TValue?> ReadNullableValueAsync<TValue>(IPostgreSqlRecord record, string columnName)
		where TValue : struct
	{
		int ordinal = record.GetOrdinal(columnName);

		return await record.IsDBNullAsync(ordinal, CancellationToken.None).ConfigureAwait(false)
			? null
			: record.GetFieldValue<TValue>(ordinal);
	}
}
