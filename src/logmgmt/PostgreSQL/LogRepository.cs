// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// PostgreSQL implementation of <see cref="ILogRepository"/> for structured log entry persistence operations.
/// </summary>
/// <param name="dataSource">The <see cref="NpgsqlDataSource"/> for database connections.</param>
/// <param name="logger">The <see cref="ILogger{LogRepository}"/> for logging operations.</param>
/// <remarks>
/// <para>
/// Writes log entries to a PostgreSQL table using the high-performance binary COPY protocol via <see cref="NpgsqlBinaryImporter"/>.
/// Supports both single-entry and batch writes.
/// </para>
/// <para>
/// The table is partitioned by month. A write that finds no partition for the month of an entry calls
/// <c>logging.sp_ensure_partitions</c> for the previous month, the current one and the next three, and repeats the write
/// once, so the database role needs <c>EXECUTE</c> on that procedure. An entry dated outside that window still fails.
/// </para>
/// </remarks>
/// <seealso cref="ILogRepository"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of ILogRepository, so it is not actually unused.")]
internal sealed class LogRepository(
	NpgsqlDataSource dataSource,
	ILogger<LogRepository> logger) : ILogRepository
{
	/// <summary>The months before the current one whose partitions a recovery ensures, as the schema script does.</summary>
	private const int PARTITION_MONTHS_BACK = 1;

	/// <summary>The months after the current one whose partitions a recovery ensures, as the schema script does.</summary>
	private const int PARTITION_MONTHS_AHEAD = 3;

	/// <summary>
	/// Writes a batch of <see cref="LogEntry"/> records to the <see cref="NpgsqlBinaryImporter"/> stream using the PostgreSQL binary COPY protocol.
	/// </summary>
	/// <param name="writer">The <see cref="NpgsqlBinaryImporter"/> used to stream rows into the target table.</param>
	/// <param name="logEntries">The collection of <see cref="LogEntry"/> records to write.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous write operation.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	private static async Task WriteDataAsync(NpgsqlBinaryImporter writer, IReadOnlyList<LogEntry> logEntries, CancellationToken cancellationToken)
	{
		foreach (LogEntry logEntry in logEntries)
		{
			await writer.StartRowAsync(cancellationToken).ConfigureAwait(false);

			await writer.WriteAsync(logEntry.ApplicationId, NpgsqlDbType.Uuid, cancellationToken).ConfigureAwait(false);
			await writer.WriteAsync(logEntry.Timestamp.UtcDateTime, NpgsqlDbType.TimestampTz, cancellationToken).ConfigureAwait(false);
			await writer.WriteAsync(logEntry.Level, NpgsqlDbType.Varchar, cancellationToken).ConfigureAwait(false);
			if (logEntry.TraceId is null)
			{
				await writer.WriteNullAsync(cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await writer.WriteAsync(logEntry.TraceId, NpgsqlDbType.Varchar, cancellationToken).ConfigureAwait(false);
			}
			if (logEntry.SpanId is null)
			{
				await writer.WriteNullAsync(cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await writer.WriteAsync(logEntry.SpanId, NpgsqlDbType.Varchar, cancellationToken).ConfigureAwait(false);
			}
			if (logEntry.Exception is null)
			{
				await writer.WriteNullAsync(cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await writer.WriteAsync(logEntry.Exception, NpgsqlDbType.Text, cancellationToken).ConfigureAwait(false);
			}
			await writer.WriteAsync(logEntry.Message, NpgsqlDbType.Text, cancellationToken).ConfigureAwait(false);
			await writer.WriteAsync(logEntry.Properties, NpgsqlDbType.Hstore, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Writes a single <see cref="LogEntry"/> to the PostgreSQL logging table using a parameterized INSERT statement.
	/// </summary>
	/// <param name="logEntry">The <see cref="LogEntry"/> to persist.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous write operation.</returns>
	/// <exception cref="Exception">Re-throws any exception that occurs during database execution after logging it.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public async Task WriteAsync(LogEntry logEntry, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(logEntry);

		const string insertCommand =    """
												INSERT INTO
													LOGGING.LOGS (
														APPLICATION_ID,
														TIMESTAMP,
														LEVEL,
														TRACE_ID,
														SPAN_ID,
														EXCEPTION,
														MESSAGE,
														PROPERTIES
													)
												VALUES
													(
														@APPLICATION_ID,
														@TIMESTAMP,
														@LEVEL,
														@TRACE_ID,
														@SPAN_ID,
														@EXCEPTION,
														@MESSAGE,
														@PROPERTIES
													)
												""";

		await WriteEnsuringPartitionsAsync(
			() => dataSource.ExecuteNonQueryAsync(insertCommand, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("APPLICATION_ID", NpgsqlDbType.Uuid, logEntry.ApplicationId);
				parameters.AddWithValue("TIMESTAMP", NpgsqlDbType.TimestampTz, logEntry.Timestamp.UtcDateTime);
				parameters.AddWithValue("LEVEL", NpgsqlDbType.Varchar, logEntry.Level);
				if (logEntry.TraceId is null)
				{
					parameters.AddWithValue("TRACE_ID", NpgsqlDbType.Varchar, DBNull.Value);
				}
				else
				{
					parameters.AddWithValue("TRACE_ID", NpgsqlDbType.Varchar, logEntry.TraceId);
				}
				if (logEntry.SpanId is null)
				{
					parameters.AddWithValue("SPAN_ID", NpgsqlDbType.Varchar, DBNull.Value);
				}
				else
				{
					parameters.AddWithValue("SPAN_ID", NpgsqlDbType.Varchar, logEntry.SpanId);
				}
				if (logEntry.Exception is null)
				{
					parameters.AddWithValue("EXCEPTION", NpgsqlDbType.Text, DBNull.Value);
				}
				else
				{
					parameters.AddWithValue("EXCEPTION", NpgsqlDbType.Text, logEntry.Exception);
				}
				parameters.AddWithValue("MESSAGE", NpgsqlDbType.Text, logEntry.Message);
				parameters.AddWithValue("PROPERTIES", NpgsqlDbType.Hstore, logEntry.Properties);
			}, cancellationToken: cancellationToken),
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Writes a batch of <see cref="LogEntry"/> records to the PostgreSQL logging table using the high-performance binary COPY protocol.
	/// </summary>
	/// <param name="logEntries">The read-only list of <see cref="LogEntry"/> records to persist. No-op when the list is empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous write operation.</returns>
	/// <exception cref="Exception">Re-throws any exception that occurs during binary import after logging it.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// Uses the PostgreSQL binary COPY protocol via <see cref="NpgsqlBinaryImporter"/> for efficient bulk inserts.
	/// </para>
	/// </remarks>
	public async Task WriteAsync(IReadOnlyList<LogEntry> logEntries, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(logEntries);

		if (logEntries.Count == 0)
		{
			return;
		}

		const string copyCommand = """
			COPY LOGGING.LOGS (
				APPLICATION_ID,
				TIMESTAMP,
				LEVEL,
				TRACE_ID,
				SPAN_ID,
				EXCEPTION,
				MESSAGE,
				PROPERTIES
			) FROM STDIN (FORMAT BINARY)
			""";

		// A failed COPY stores nothing, so repeating it writes every entry once.
		await WriteEnsuringPartitionsAsync(
			() => dataSource.ExecuteBinaryImportAsync(copyCommand, writer => WriteDataAsync(writer, logEntries, cancellationToken), cancellationToken),
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Runs a write and, when it found no partition for an entry's month, creates the partitions and runs it once more.
	/// </summary>
	/// <param name="write">The write; it must store nothing when it fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous write operation.</returns>
	/// <exception cref="Exception">
	/// Re-throws, after logging it, any other failure of the write, a failure to create the partitions, and a failure of
	/// the repeated write.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// An entry dated before or after the ensured window still fails after the repeat.
	/// </para>
	/// </remarks>
	private async Task WriteEnsuringPartitionsAsync(Func<Task> write, CancellationToken cancellationToken)
	{
		try
		{
			try
			{
				await write().ConfigureAwait(false);
			}
			catch (PostgresException ex) when (LogPartitionErrors.IsMissingPartition(ex))
			{
				await dataSource.ExecuteNonQueryAsync("CALL LOGGING.SP_ENSURE_PARTITIONS(@P_MONTHS_BACK, @P_MONTHS_AHEAD)", parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_MONTHS_BACK", PARTITION_MONTHS_BACK);
					parameters.AddWithValue("P_MONTHS_AHEAD", PARTITION_MONTHS_AHEAD);
				}, cancellationToken: cancellationToken).ConfigureAwait(false);

				await write().ConfigureAwait(false);
			}
		}
		catch (Exception ex)
		{
			logger.LogLogWriteError(ex);
			throw;
		}
	}
}
