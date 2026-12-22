// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowInsightsStore"/> surface: the entity total, the workflow trend, the paged history
/// read, the recent runs and the child workflows, over <c>FN_COUNT_ENTITIES</c>, <c>FN_GET_WORKFLOW_TREND</c>,
/// <c>FN_GET_HISTORY_PAGE</c>, <c>FN_GET_RECENT_RUNS</c> and <c>FN_GET_CHILD_WORKFLOWS</c>.
/// </summary>
internal partial class PostgreSqlWorkflowStateStore : IWorkflowInsightsStore
{
	/// <inheritdoc />
	async Task<long> IWorkflowInsightsStore.CountEntitiesAsync(WorkflowEntityQuery query, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(query);

		const string sql = "SELECT * FROM WORKFLOW.FN_COUNT_ENTITIES(@P_HUB, @P_INSTANCE_ID_PREFIX, @P_LOCKED_ONLY, @P_NAME_PATTERNS)";

		try
		{
			return await DataSource.ExecuteScalarAsync<long>(sql, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID_PREFIX", (object?)query.InstanceIdStartsWith ?? DBNull.Value);
				parameters.AddWithValue("P_LOCKED_ONLY", (object?)query.LockedOnly ?? DBNull.Value);
				parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", query.AllowedNamePatterns));
			}, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentOutOfRangeException">The interval is not positive.</exception>
	async Task<IReadOnlyList<WorkflowTrendBucket>> IWorkflowInsightsStore.GetTrendAsync(WorkflowTrendQuery query, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(query.Bucket, TimeSpan.Zero);

		const string sql = """
			SELECT * FROM WORKFLOW.FN_GET_WORKFLOW_TREND(
				@P_HUB, @P_TIME_FROM, @P_TIME_TO, @P_BUCKET, @P_NAME_PREFIX, @P_TAGS::JSONB, @P_INCLUDE_HIDDEN, @P_NAME_PATTERNS)
			""";

		try
		{
			// The routine returns one row per interval for creations and one per interval and status for completions.
			SortedDictionary<DateTime, (long Created, Dictionary<WorkflowStatus, long> Completed)> buckets = [];
			await foreach ((DateTime start, WorkflowStatus? completedStatus, long count) in DataSource.ExecuteReaderStreamAsync(sql, ReadTrendRowAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_TIME_FROM", AsUtc(query.TimeFrom));
				parameters.AddWithValue("P_TIME_TO", AsUtc(query.TimeTo));
				parameters.AddWithValue("P_BUCKET", query.Bucket);
				parameters.AddWithValue("P_NAME_PREFIX", (object?)query.NamePrefix ?? DBNull.Value);
				parameters.AddWithValue("P_TAGS", NpgsqlDbType.Text, (object?)SerializeQueryTags(query.Tags) ?? DBNull.Value);
				parameters.AddWithValue("P_INCLUDE_HIDDEN", query.IncludeHidden);
				parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", query.AllowedNamePatterns));
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				if (!buckets.TryGetValue(start, out (long Created, Dictionary<WorkflowStatus, long> Completed) tally))
				{
					tally = (0, new Dictionary<WorkflowStatus, long>());
				}

				if (completedStatus is { } status)
				{
					tally.Completed[status] = count;
				}
				else
				{
					tally.Created = count;
				}

				buckets[start] = tally;
			}

			return [.. buckets.Select(bucket => new WorkflowTrendBucket
			{
				Start = bucket.Key,
				Created = bucket.Value.Created,
				CompletedByStatus = bucket.Value.Completed,
			})];
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="pageSize"/> is zero or negative.</exception>
	async Task<IReadOnlyList<WorkflowHistoryEnvelope>> IWorkflowInsightsStore.GetHistoryPageAsync(
		string instanceId,
		string executionId,
		long? afterSequence,
		int? pageSize,
		CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(executionId);
		if (pageSize is { } size)
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size, nameof(pageSize));
		}

		const string sql = "SELECT * FROM WORKFLOW.FN_GET_HISTORY_PAGE(@P_HUB, @P_INSTANCE_ID, @P_EXECUTION_ID, @P_AFTER_SEQUENCE, @P_PAGE_SIZE)";

		try
		{
			List<WorkflowHistoryEnvelope> results = [];
			await foreach (WorkflowHistoryEnvelope envelope in DataSource.ExecuteReaderStreamAsync(sql, ReadHistoryEnvelopeAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", instanceId);
				parameters.AddWithValue("P_EXECUTION_ID", executionId);
				parameters.AddWithValue("P_AFTER_SEQUENCE", (object?)afterSequence ?? DBNull.Value);
				parameters.AddWithValue("P_PAGE_SIZE", (object?)pageSize ?? DBNull.Value);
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
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is zero or negative.</exception>
	Task<IReadOnlyList<WorkflowSnapshot>> IWorkflowInsightsStore.GetRecentRunsAsync(string name, int count, CancellationToken cancellationToken)
		=> ((IWorkflowInsightsStore)this).GetRecentRunsAsync(name, count, includeHidden: false, cancellationToken);

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is zero or negative.</exception>
	async Task<IReadOnlyList<WorkflowSnapshot>> IWorkflowInsightsStore.GetRecentRunsAsync(string name, int count, bool includeHidden, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

		const string sql = "SELECT * FROM WORKFLOW.FN_GET_RECENT_RUNS(@P_HUB, @P_NAME, @P_LIMIT, @P_INCLUDE_HIDDEN)";

		try
		{
			List<WorkflowSnapshot> results = [];
			await foreach (WorkflowSnapshot snapshot in DataSource.ExecuteReaderStreamAsync(sql, ReadSummarySnapshotAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_NAME", name);
				parameters.AddWithValue("P_LIMIT", Math.Min(count, Options.MaxPageSize));
				parameters.AddWithValue("P_INCLUDE_HIDDEN", includeHidden);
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
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="parentInstanceId"/> or <paramref name="parentExecutionIds"/> is empty.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="parentInstanceId"/> or <paramref name="parentExecutionIds"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="pageSize"/> is zero or negative.</exception>
	/// <exception cref="ContinuationTokenMismatchException"><paramref name="continuationToken"/> was issued for another list.</exception>
	async Task<WorkflowQueryResult> IWorkflowInsightsStore.QueryChildWorkflowsAsync(
		string parentInstanceId,
		IReadOnlyList<string> parentExecutionIds,
		int pageSize,
		string? continuationToken,
		CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(parentInstanceId);
		ArgumentNullException.ThrowIfNull(parentExecutionIds);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
		if (parentExecutionIds.Count == 0)
		{
			throw new ArgumentException("At least one parent execution is required.", nameof(parentExecutionIds));
		}

		ContinuationTokenPayload? cursor = DecodeContinuationToken(continuationToken);
		if (cursor is { Descending: true })
		{
			throw new ContinuationTokenMismatchException("The continuation token was issued for another list. Start again without a token.");
		}

		int size = Math.Min(pageSize, Options.MaxPageSize);

		const string sql = """
			SELECT * FROM WORKFLOW.FN_GET_CHILD_WORKFLOWS(
				@P_HUB, @P_PARENT_INSTANCE_ID, @P_PARENT_EXECUTION_IDS, @P_PAGE_SIZE,
				@P_CONTINUATION_CREATED_AT, @P_CONTINUATION_INSTANCE_ID)
			""";

		try
		{
			List<WorkflowSnapshot> results = [];
			await foreach (WorkflowSnapshot snapshot in DataSource.ExecuteReaderStreamAsync(sql, ReadSummarySnapshotAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_PARENT_INSTANCE_ID", parentInstanceId);
				parameters.AddWithValue("P_PARENT_EXECUTION_IDS", parentExecutionIds.ToArray());
				parameters.AddWithValue("P_PAGE_SIZE", size);
				parameters.AddWithValue("P_CONTINUATION_CREATED_AT", (object?)AsUtc(cursor?.ExecutionCreatedAt) ?? DBNull.Value);
				parameters.AddWithValue("P_CONTINUATION_INSTANCE_ID", (object?)cursor?.InstanceId ?? DBNull.Value);
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(snapshot);
			}

			// As QueryAsync: a full page is not proof there is another one.
			string? nextToken = results.Count == size
				? EncodeContinuationToken(results[^1].CreatedTime, results[^1].Instance.InstanceId, descending: false)
				: null;

			return new WorkflowQueryResult { Instances = results, ContinuationToken = nextToken };
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <summary>Reads one row of <c>FN_GET_WORKFLOW_TREND</c>.</summary>
	/// <param name="record">The current row.</param>
	/// <returns>The interval, the status completions are counted under or <see langword="null"/> for creations, and the count.</returns>
	private static async Task<(DateTime Start, WorkflowStatus? CompletedStatus, long Count)> ReadTrendRowAsync(IPostgreSqlRecord record)
	{
		string? completedStatus = await ReadNullableStringAsync(record, "completed_status").ConfigureAwait(false);

		return (
			record.GetFieldValue<DateTime>(record.GetOrdinal("bucket_start")),
			completedStatus is null ? null : Enum.Parse<WorkflowStatus>(completedStatus),
			record.GetFieldValue<long>(record.GetOrdinal("item_count")));
	}
}
