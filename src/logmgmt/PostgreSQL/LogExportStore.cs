// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using NpgsqlTypes;

namespace GoldBull.LogMgmt;

/// <summary>PostgreSQL implementation of <see cref="ILogExportStore"/>: reads by arrival and records into <c>logging.exports</c>.</summary>
/// <param name="dataSource">The database, whose <c>logging</c> schema is at version 5 or later.</param>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The statement is composed of constants of this class; every value is a parameter.")]
internal sealed class LogExportStore(NpgsqlDataSource dataSource) : ILogExportStore
{
	// The characters of a page, which is what a batch of 1 MiB can take at most.
	private const int MAXIMUM_PAGE_LENGTH = 1024 * 1024;

	private const string SELECT =
		"SELECT ID, APPLICATION_ID, TIMESTAMP, LEVEL, TRACE_ID, SPAN_ID, MESSAGE, PROPERTIES, CREATED_AT, ";

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">Thrown when the arrival time index is not built.</exception>
	public async Task<LogExportPage> ReadAsync(LogExportQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentOutOfRangeException.ThrowIfLessThan(query.Limit, 1, nameof(query));
		if (query.ApplicationIds is { Count: 0 })
		{
			return new LogExportPage { Entries = [], HasMore = false };
		}

		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			// Without the index, every page would read every partition from its start.
			NpgsqlCommand index = new("SELECT indisvalid FROM pg_catalog.pg_index WHERE indexrelid = to_regclass('logging.idx_logging_logs_created_at')", connection);
			await using (index.ConfigureAwait(false))
			{
				if (await index.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not true)
				{
					throw new InvalidOperationException("The arrival time index of logging.logs is not built, so nothing is exported. Run goldbull-db index-logs.");
				}
			}

			NpgsqlCommand command = new() { Connection = connection };
			await using (command.ConfigureAwait(false))
			{
				command.CommandText = Build(query, command.Parameters);
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					(List<LogExportEntry> entries, bool full) = await ReadEntriesAsync(reader, cancellationToken).ConfigureAwait(false);

					return new LogExportPage { Entries = entries, HasMore = full || entries.Count == query.Limit };
				}
			}
		}
	}

	/// <inheritdoc/>
	public async Task RecordAsync(LogExportRecord record, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(record);

		NpgsqlCommand command = dataSource.CreateCommand(
			"INSERT INTO LOGGING.EXPORTS (DESTINATION, RECEIVED_FROM, RECEIVED_TO, ENTRY_COUNT, REJECTED_COUNT, ACTOR) "
			+ "VALUES (@DESTINATION, @FROM, @TO, @COUNT, @REJECTED, @ACTOR)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("DESTINATION", NpgsqlDbType.Text, record.Destination);
			_ = command.Parameters.AddWithValue("FROM", NpgsqlDbType.TimestampTz, record.ReceivedFrom.UtcDateTime);
			_ = command.Parameters.AddWithValue("TO", NpgsqlDbType.TimestampTz, record.ReceivedTo.UtcDateTime);
			_ = command.Parameters.AddWithValue("COUNT", NpgsqlDbType.Integer, record.EntryCount);
			_ = command.Parameters.AddWithValue("REJECTED", NpgsqlDbType.Integer, record.RejectedCount);
			_ = command.Parameters.AddWithValue("ACTOR", NpgsqlDbType.Text, record.Actor);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Builds the statement of one page from fixed fragments and binds its values.</summary>
	/// <param name="query">The query.</param>
	/// <param name="parameters">The collection the values are added to.</param>
	/// <returns>The statement.</returns>
	internal static string Build(LogExportQuery query, NpgsqlParameterCollection parameters)
	{
		StringBuilder sql = new(SELECT);
		_ = sql.Append(query.ExcludeException ? "NULL::TEXT" : "EXCEPTION")
			.Append(" AS EXCEPTION FROM LOGGING.LOGS WHERE CREATED_AT >= @FROM AND CREATED_AT < @TO");
		_ = parameters.AddWithValue("FROM", NpgsqlDbType.TimestampTz, query.ReceivedFrom.UtcDateTime);
		_ = parameters.AddWithValue("TO", NpgsqlDbType.TimestampTz, query.ReceivedTo.UtcDateTime);

		if (query.ApplicationIds is not null)
		{
			_ = sql.Append(" AND APPLICATION_ID = ANY(@APPLICATION_IDS)");
			_ = parameters.AddWithValue("APPLICATION_IDS", NpgsqlDbType.Array | NpgsqlDbType.Uuid, query.ApplicationIds.ToArray());
		}

		_ = sql.Append(query.MinimumLevel switch
		{
			null or "Trace" => string.Empty,
			"Debug" => " AND LEVEL IN ('Debug', 'Information', 'Warning', 'Error', 'Critical')",
			"Information" => " AND LEVEL IN ('Information', 'Warning', 'Error', 'Critical')",
			"Warning" => " AND LEVEL IN ('Warning', 'Error', 'Critical')",
			"Error" => " AND LEVEL IN ('Error', 'Critical')",
			"Critical" => " AND LEVEL = 'Critical'",
			_ => throw new ArgumentException("The level is not known.", nameof(query)),
		});

		if (query.AfterReceivedAt is { } after && query.AfterId is { } id)
		{
			// The first comparison bounds the index scan; the second is the keyset.
			_ = sql.Append(" AND CREATED_AT >= @AFTER AND (CREATED_AT, ID) > (@AFTER, @AFTER_ID)");
			_ = parameters.AddWithValue("AFTER", NpgsqlDbType.TimestampTz, after.UtcDateTime);
			_ = parameters.AddWithValue("AFTER_ID", NpgsqlDbType.Uuid, id);
		}

		_ = sql.Append(" ORDER BY CREATED_AT, ID LIMIT @LIMIT");
		_ = parameters.AddWithValue("LIMIT", NpgsqlDbType.Integer, query.Limit);

		return sql.ToString();
	}

	// Stops once the texts fill a batch, so that a page of large entries is not held as a whole.
	private static async Task<(List<LogExportEntry> Entries, bool Full)> ReadEntriesAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		List<LogExportEntry> entries = [];
		long length = 0;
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
				Message = reader.GetString(6),
				Exception = await reader.IsDBNullAsync(9, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(9),
			};
			Dictionary<string, string?> properties = await reader.GetFieldValueAsync<Dictionary<string, string?>>(7, cancellationToken).ConfigureAwait(false);
			foreach ((string key, string? value) in properties)
			{
				record.Properties[key] = value ?? string.Empty;
			}

			entries.Add(new LogExportEntry
			{
				Record = record,
				ReceivedAt = await reader.GetFieldValueAsync<DateTimeOffset>(8, cancellationToken).ConfigureAwait(false),
			});

			length += record.Message.Length + (record.Exception?.Length ?? 0)
				+ record.Properties.Sum(static property => (long)property.Key.Length + property.Value.Length);
			if (length >= MAXIMUM_PAGE_LENGTH)
			{
				return (entries, true);
			}
		}

		return (entries, false);
	}
}
