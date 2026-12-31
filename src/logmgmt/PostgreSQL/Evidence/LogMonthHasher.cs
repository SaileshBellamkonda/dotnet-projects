// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using NpgsqlTypes;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>The rows of one month that arrived in one window.</summary>
internal sealed record LogMonthDigest(string Month, int Window, long Rows, string Hash);

/// <summary>Hashes the entries month by month, in the order (arrival time, id), split at the ends of windows.</summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The only text put into a statement is a table name of the form logs_yyyy_mm.")]
internal static class LogMonthHasher
{
	private const string COLUMNS =
		"SELECT id, application_id, timestamp, level, trace_id, span_id, exception, message, properties, created_at, created_by, "
		+ "to_char(timestamp AT TIME ZONE 'UTC', '\"logs_\"YYYY_MM') AS month FROM ";

	private const string RANGE =
		" WHERE (@FROM IS NULL OR created_at >= @FROM) AND (@TO IS NULL OR created_at < @TO) "
		+ "AND (@MONTH_FROM IS NULL OR (timestamp >= @MONTH_FROM AND timestamp < @MONTH_TO))";

	/// <summary>Reads the month tables that are not part of <c>logging.logs</c> now: detached, or being detached.</summary>
	/// <param name="connection">An open connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns every month table with whether it is apart from <c>logging.logs</c>.</returns>
	internal static async Task<Dictionary<string, bool>> ReadMonthTablesAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(
			"SELECT c.relname::text, h.inhrelid IS NULL OR h.inhdetachpending FROM pg_catalog.pg_class AS c "
			+ "JOIN pg_catalog.pg_namespace AS n ON n.oid = c.relnamespace "
			+ "LEFT JOIN pg_catalog.pg_inherits AS h ON h.inhrelid = c.oid AND h.inhparent = to_regclass('logging.logs') "
			+ "WHERE n.nspname = 'logging' AND c.relkind = 'r' AND c.relname ~ '^logs_[0-9]{4}_(0[1-9]|1[0-2])$'",
			connection);
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				Dictionary<string, bool> tables = new(StringComparer.Ordinal);
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					tables.Add(reader.GetString(0), reader.GetBoolean(1));
				}

				return tables;
			}
		}
	}

	/// <summary>Gets the first day of the month of a table, in UTC.</summary>
	/// <param name="month">The table name, <c>logs_yyyy_mm</c>.</param>
	/// <returns>The start of the month.</returns>
	internal static DateTimeOffset Start(string month)
		=> new(DateOnly.ParseExact(month.AsSpan("logs_".Length), "yyyy_MM", CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

	/// <summary>Hashes the entries that arrived in a range, of one month or of all, detached month tables included.</summary>
	/// <param name="connection">An open connection.</param>
	/// <param name="from">The start of the arrival range, or <see langword="null"/> for none.</param>
	/// <param name="to">The end of the arrival range, or <see langword="null"/> for none.</param>
	/// <param name="ends">
	/// The ends of the windows, ascending; a row belongs to the first window that ends after its arrival, and to
	/// <c>ends.Count</c> when none does.
	/// </param>
	/// <param name="month">One month table, or <see langword="null"/> for all.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the digests, ordered by month and window.</returns>
	internal static async Task<List<LogMonthDigest>> HashAsync(
		NpgsqlConnection connection,
		DateTimeOffset? from,
		DateTimeOffset? to,
		IReadOnlyList<DateTimeOffset> ends,
		string? month,
		CancellationToken cancellationToken)
	{
		Dictionary<string, bool> tables = await ReadMonthTablesAsync(connection, cancellationToken).ConfigureAwait(false);
		List<string> sources = [.. tables.Where(table => table.Value && (month is null || table.Key == month)).Select(static table => "logging." + table.Key)];
		if (month is null || !tables.TryGetValue(month, out bool apart) || !apart)
		{
			sources.Insert(0, "logging.logs");
		}

		List<LogMonthDigest> digests = [];
		foreach (string source in sources)
		{
			// The month bounds are for the parent only, so that it reads one partition.
			string? bounds = month is not null && source == "logging.logs" ? month : null;
			await HashSourceAsync(connection, source, from, to, bounds, ends, digests, cancellationToken).ConfigureAwait(false);
		}

		return [.. digests.OrderBy(static digest => digest.Month, StringComparer.Ordinal).ThenBy(static digest => digest.Window)];
	}

	private static async Task HashSourceAsync(
		NpgsqlConnection connection,
		string source,
		DateTimeOffset? from,
		DateTimeOffset? to,
		string? bounds,
		IReadOnlyList<DateTimeOffset> ends,
		List<LogMonthDigest> digests,
		CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(COLUMNS + source + RANGE + " ORDER BY month, created_at, id", connection);
		await using (command.ConfigureAwait(false))
		{
			command.CommandTimeout = 0;
			Add(command, "FROM", from);
			Add(command, "TO", to);
			Add(command, "MONTH_FROM", bounds is null ? null : Start(bounds));
			Add(command, "MONTH_TO", bounds is null ? null : Start(bounds).AddMonths(1));

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				await ReadAsync(reader, ends, digests, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private static void Add(NpgsqlCommand command, string name, DateTimeOffset? value)
		=> command.Parameters.AddWithValue(name, NpgsqlDbType.TimestampTz, value is { } time ? time.UtcDateTime : DBNull.Value);

	private static async Task ReadAsync(NpgsqlDataReader reader, IReadOnlyList<DateTimeOffset> ends, List<LogMonthDigest> digests, CancellationToken cancellationToken)
	{
		using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		string? month = null;
		int window = 0;
		long rows = 0;

		void Close()
		{
			if (month is not null)
			{
				digests.Add(new LogMonthDigest(month, window, rows, Convert.ToHexStringLower(hash.GetHashAndReset())));
			}
		}

		while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
		{
			LogRowImage row = new(
				reader.GetGuid(0),
				reader.GetGuid(1),
				await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken).ConfigureAwait(false),
				reader.GetString(3),
				await reader.IsDBNullAsync(4, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(4),
				await reader.IsDBNullAsync(5, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(5),
				await reader.IsDBNullAsync(6, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(6),
				reader.GetString(7),
				await reader.GetFieldValueAsync<Dictionary<string, string?>>(8, cancellationToken).ConfigureAwait(false),
				await reader.GetFieldValueAsync<DateTimeOffset>(9, cancellationToken).ConfigureAwait(false),
				reader.GetString(10));
			string rowMonth = reader.GetString(11);

			int rowWindow = Window(ends, row.CreatedAt);
			if (rowMonth != month || rowWindow != window)
			{
				Close();
				(month, window, rows) = (rowMonth, rowWindow, 0);
			}

			hash.AppendData(LogCheckpointCanonical.Row(row));
			rows++;
		}

		Close();
	}

	private static int Window(IReadOnlyList<DateTimeOffset> ends, DateTimeOffset arrived)
	{
		int low = 0;
		int high = ends.Count;
		while (low < high)
		{
			int middle = (low + high) / 2;
			if (ends[middle] > arrived)
			{
				high = middle;
			}
			else
			{
				low = middle + 1;
			}
		}

		return low;
	}
}
