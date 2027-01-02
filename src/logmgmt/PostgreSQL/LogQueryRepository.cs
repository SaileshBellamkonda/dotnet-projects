// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// PostgreSQL implementation of <see cref="ILogQueryRepository"/> over <c>logging.logs</c>.
/// </summary>
/// <param name="dataSource">The database, whose <c>logging</c> schema is at version 2 or later.</param>
/// <param name="statementTimeout">The longest a statement of a search may run; the server cancels it with SQLSTATE 57014.</param>
/// <remarks>
/// A statement is composed of fixed fragments only, one for each filter that is set, so that each filter can use its index.
/// The values are always parameters. No exception or diagnostic of this type holds log content or a search text.
/// </remarks>
internal sealed class LogQueryRepository(NpgsqlDataSource dataSource, TimeSpan statementTimeout) : ILogQueryRepository
{
	private const string COLUMNS = "ID, APPLICATION_ID, TIMESTAMP, LEVEL, TRACE_ID, SPAN_ID, EXCEPTION, MESSAGE, PROPERTIES";

	// The same columns for a caller who may not read exception details, which then never leave the database.
	private const string COLUMNS_WITHOUT_EXCEPTION = "ID, APPLICATION_ID, TIMESTAMP, LEVEL, TRACE_ID, SPAN_ID, NULL::TEXT AS EXCEPTION, MESSAGE, PROPERTIES";

	// The expressions of the two full-text indexes; the planner uses an index only for its own expression.
	private const string MESSAGE_VECTOR = "TO_TSVECTOR('simple', LEFT(MESSAGE, 100000))";
	private const string EXCEPTION_VECTOR = "TO_TSVECTOR('simple', LEFT(EXCEPTION, 100000))";
	private const string TEXT_QUERY = "WEBSEARCH_TO_TSQUERY('simple', @TEXT)";

	/// <inheritdoc/>
	public async Task<LogPage> SearchAsync(LogQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		// The longest range is a limit of the caller; everything else is checked here again.
		query.Validate(TimeSpan.MaxValue);
		if (query.ApplicationIds is { Count: 0 })
		{
			return new LogPage { Records = [] };
		}

		NpgsqlBatchCommand search = new();
		search.CommandText = BuildSearch(query, search.Parameters);
		List<LogRecord> records = await ReadAsync(search, ReadRecordsAsync, cancellationToken).ConfigureAwait(false);
		if (records.Count <= query.PageSize)
		{
			return new LogPage { Records = records };
		}

		// One row more than the page was asked for, which tells that another page exists.
		records.RemoveAt(records.Count - 1);
		LogRecord last = records[^1];

		return new LogPage { Records = records, NextCursor = LogQueryCursor.Encode(query, last.Timestamp, last.Id) };
	}

	/// <inheritdoc/>
	public async Task<LogRecord?> GetAsync(Guid id, DateTimeOffset timestamp, bool excludeException = false, CancellationToken cancellationToken = default)
	{
		NpgsqlBatchCommand read = new($"SELECT {(excludeException ? COLUMNS_WITHOUT_EXCEPTION : COLUMNS)} FROM LOGGING.LOGS WHERE ID = @ID AND TIMESTAMP = @TIMESTAMP");
		_ = read.Parameters.AddWithValue("ID", NpgsqlDbType.Uuid, id);
		_ = read.Parameters.AddWithValue("TIMESTAMP", NpgsqlDbType.TimestampTz, timestamp.UtcDateTime);
		List<LogRecord> records = await ReadAsync(read, ReadRecordsAsync, cancellationToken).ConfigureAwait(false);

		return records.Count == 0 ? null : records[0];
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<bool>> MatchTextAsync(string searchText, IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(searchText);
		ArgumentNullException.ThrowIfNull(texts);

		// A search without text filters nothing.
		if (string.IsNullOrWhiteSpace(searchText) || texts.Count == 0)
		{
			return [.. Enumerable.Repeat(true, texts.Count)];
		}

		// The texts are matched with the expression of the message index, under the name of the message column.
		NpgsqlBatchCommand match = new(
			$"SELECT {MESSAGE_VECTOR} @@ {TEXT_QUERY} FROM UNNEST(@TEXTS) WITH ORDINALITY AS T(MESSAGE, POSITION) ORDER BY T.POSITION");
		_ = match.Parameters.AddWithValue("TEXT", NpgsqlDbType.Text, searchText);
		_ = match.Parameters.AddWithValue("TEXTS", NpgsqlDbType.Array | NpgsqlDbType.Text, texts.ToArray());

		return await ReadAsync(
			match,
			static async (reader, token) =>
			{
				List<bool> matches = [];
				while (await reader.ReadAsync(token).ConfigureAwait(false))
				{
					matches.Add(reader.GetBoolean(0));
				}

				return matches;
			},
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Builds the statement of one search from fixed fragments and binds its values.</summary>
	/// <param name="query">A validated query.</param>
	/// <param name="parameters">The collection the values are added to.</param>
	/// <returns>The statement, which reads one row more than the page size.</returns>
	internal static string BuildSearch(LogQuery query, NpgsqlParameterCollection parameters)
	{
		StringBuilder sql = new($"SELECT {(query.ExcludeException ? COLUMNS_WITHOUT_EXCEPTION : COLUMNS)} FROM LOGGING.LOGS WHERE TIMESTAMP >= @FROM AND TIMESTAMP < @TO");
		_ = parameters.AddWithValue("FROM", NpgsqlDbType.TimestampTz, query.From!.Value.UtcDateTime);
		_ = parameters.AddWithValue("TO", NpgsqlDbType.TimestampTz, query.To!.Value.UtcDateTime);

		if (query.ApplicationIds is not null)
		{
			_ = sql.Append(" AND APPLICATION_ID = ANY(@APPLICATION_IDS)");
			_ = parameters.AddWithValue("APPLICATION_IDS", NpgsqlDbType.Array | NpgsqlDbType.Uuid, query.ApplicationIds.ToArray());
		}

		// Literals, so that the partial index of errors stays usable.
		_ = sql.Append(query.MinimumLevel switch
		{
			"Debug" => " AND LEVEL IN ('Debug', 'Information', 'Warning', 'Error', 'Critical')",
			"Information" => " AND LEVEL IN ('Information', 'Warning', 'Error', 'Critical')",
			"Warning" => " AND LEVEL IN ('Warning', 'Error', 'Critical')",
			"Error" => " AND LEVEL IN ('Error', 'Critical')",
			"Critical" => " AND LEVEL = 'Critical'",
			_ => string.Empty,
		});

		if (query.TraceId is not null)
		{
			_ = sql.Append(" AND TRACE_ID = @TRACE_ID");
			_ = parameters.AddWithValue("TRACE_ID", NpgsqlDbType.Text, query.TraceId);
		}

		if (query.SpanId is not null)
		{
			_ = sql.Append(" AND SPAN_ID = @SPAN_ID");
			_ = parameters.AddWithValue("SPAN_ID", NpgsqlDbType.Text, query.SpanId);
		}

		if (query.Properties.Count > 0)
		{
			_ = sql.Append(" AND PROPERTIES @> @PROPERTIES");
			_ = parameters.AddWithValue("PROPERTIES", NpgsqlDbType.Hstore, query.Properties.ToDictionary());
		}

		if (query.HasException is bool hasException)
		{
			_ = sql.Append(hasException ? " AND EXCEPTION IS NOT NULL" : " AND EXCEPTION IS NULL");
		}

		if (!string.IsNullOrWhiteSpace(query.Text))
		{
			_ = sql.Append(query.SearchExceptionText
				// The IS NOT NULL repeats the predicate of the partial index, which makes it usable.
				? $" AND ({MESSAGE_VECTOR} @@ {TEXT_QUERY} OR (EXCEPTION IS NOT NULL AND {EXCEPTION_VECTOR} @@ {TEXT_QUERY}))"
				: $" AND {MESSAGE_VECTOR} @@ {TEXT_QUERY}");
			_ = parameters.AddWithValue("TEXT", NpgsqlDbType.Text, query.Text);
		}

		if (query.Cursor is not null)
		{
			// The first comparison prunes the partitions; the second is the keyset.
			LogQueryCursor cursor = LogQueryCursor.Decode(query, query.Cursor);
			_ = sql.Append(" AND TIMESTAMP <= @CURSOR_TIMESTAMP AND (TIMESTAMP, ID) < (@CURSOR_TIMESTAMP, @CURSOR_ID)");
			_ = parameters.AddWithValue("CURSOR_TIMESTAMP", NpgsqlDbType.TimestampTz, cursor.Timestamp.UtcDateTime);
			_ = parameters.AddWithValue("CURSOR_ID", NpgsqlDbType.Uuid, cursor.Id);
		}

		_ = sql.Append(" ORDER BY TIMESTAMP DESC, ID DESC LIMIT @LIMIT");
		_ = parameters.AddWithValue("LIMIT", NpgsqlDbType.Integer, query.PageSize + 1);

		return sql.ToString();
	}

	private static async Task<List<LogRecord>> ReadRecordsAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		List<LogRecord> records = [];
		while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
		{
			LogRecord record = new()
			{
				Id = reader.GetGuid(0),
				ApplicationId = reader.GetGuid(1),
				Timestamp = await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken).ConfigureAwait(false),
				Level = reader.GetString(3),
				TraceId = await reader.IsDBNullAsync(4, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(4),
				SpanId = await reader.IsDBNullAsync(5, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(5),
				Exception = await reader.IsDBNullAsync(6, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(6),
				Message = reader.GetString(7),
			};

			// Another writer than this store's can have stored a key without a value.
			Dictionary<string, string?> properties = await reader.GetFieldValueAsync<Dictionary<string, string?>>(8, cancellationToken).ConfigureAwait(false);
			foreach ((string key, string? value) in properties)
			{
				record.Properties[key] = value ?? string.Empty;
			}

			records.Add(record);
		}

		return records;
	}

	// The statements of a batch share one transaction, so the local setting ends with it and never reaches the pool.
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The statements are composed of constants of this class; every value is a parameter.")]
	private async Task<T> ReadAsync<T>(
		NpgsqlBatchCommand command,
		Func<NpgsqlDataReader, CancellationToken, Task<T>> read,
		CancellationToken cancellationToken)
	{
		NpgsqlBatch batch = dataSource.CreateBatch();
		await using (batch.ConfigureAwait(false))
		{
			// The client waits a little longer than the server, so that the server's cancellation is the one reported.
			batch.Timeout = (int)Math.Ceiling(statementTimeout.TotalSeconds) + 5;

			NpgsqlBatchCommand timeout = new("SELECT set_config('statement_timeout', @MILLISECONDS, true)");
			_ = timeout.Parameters.AddWithValue("MILLISECONDS", NpgsqlDbType.Text, ((long)statementTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture));
			batch.BatchCommands.Add(timeout);
			batch.BatchCommands.Add(command);

			NpgsqlDataReader reader = await batch.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				_ = await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);

				return await read(reader, cancellationToken).ConfigureAwait(false);
			}
		}
	}
}
