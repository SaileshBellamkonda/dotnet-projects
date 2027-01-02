// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>What one retention run did, or in a dry run would do, by table name.</summary>
/// <param name="Skipped">Whether another run was active, so nothing was looked at.</param>
/// <param name="Dropped">The dropped months.</param>
/// <param name="Reattached">The months attached again.</param>
/// <param name="Held">The expired months that a hold keeps.</param>
internal sealed record LogRetentionRunResult(
	bool Skipped,
	IReadOnlyList<string> Dropped,
	IReadOnlyList<string> Reattached,
	IReadOnlyList<string> Held);

/// <summary>Detaches and drops the months that are older than the kept ones and that no legal hold covers.</summary>
/// <remarks>
/// <para>
/// The data source must log in as a member of <c>goldbull_owner</c>: PostgreSQL does not allow the concurrent detach in a
/// routine. Each statement runs on its own, so a run can stop between any two; the next run finishes it.
/// </para>
/// <para>
/// Every month is checked again under the retention lock, which a new hold waits for, before anything is done with it. A
/// table that was detached by someone else is never dropped.
/// </para>
/// <para>
/// With checkpoints registered, what they cover of a month is recorded in their chain before it is dropped.
/// </para>
/// </remarks>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The only text put into a statement is a table name of the form logs_yyyy_mm and the dates it stands for.")]
internal sealed partial class LogRetentionService(
	NpgsqlDataSource dataSource,
	LogRetentionOptions options,
	TimeProvider timeProvider,
	ILogger<LogRetentionService> logger,
	LogRetirementRecorder? recorder = null) : BackgroundService
{
	// The first key is that of the partition routine; 2 is shared with the hold routine, 3 lets one run at a time.
	private const string LOCK_HOLDS = "SELECT pg_catalog.pg_advisory_lock(1819240307, 2)";

	private const string UNLOCK_HOLDS = "SELECT pg_catalog.pg_advisory_unlock(1819240307, 2)";

	private const string TRY_LOCK_RUN = "SELECT pg_catalog.pg_try_advisory_lock(1819240307, 3)";

	private const string UNLOCK_RUN = "SELECT pg_catalog.pg_advisory_unlock(1819240307, 3)";

	/// <summary>Does one run.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what was done.</returns>
	/// <exception cref="InvalidOperationException">Thrown when a month could not be handled; the other months were.</exception>
	internal async Task<LogRetentionRunResult> RunOnceAsync(CancellationToken cancellationToken = default)
	{
		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			if (await ScalarAsync(connection, TRY_LOCK_RUN, cancellationToken).ConfigureAwait(false) is not true)
			{
				LogRunSkipped(logger);

				return new LogRetentionRunResult(true, [], [], []);
			}

			try
			{
				return await RunLockedAsync(connection, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				await UnlockAsync(connection, UNLOCK_RUN).ConfigureAwait(false);
			}
		}
	}

	/// <inheritdoc/>
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		if (!options.Enabled)
		{
			return;
		}

		while (!stoppingToken.IsCancellationRequested)
		{
			try
			{
				_ = await RunOnceAsync(stoppingToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException or TimeoutException)
			{
				LogRunFailed(logger, exception);
			}

			await Task.Delay(options.Interval, timeProvider, stoppingToken).ConfigureAwait(false);
		}
	}

	private async Task<LogRetentionRunResult> RunLockedAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
	{
		string lockTimeout = ((long)options.LockTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture);
		_ = await ScalarAsync(connection, $"SELECT pg_catalog.set_config('lock_timeout', '{lockTimeout}', false)", cancellationToken).ConfigureAwait(false);

		HashSet<string> expired = [.. await ReadExpiredAsync(connection, cancellationToken).ConfigureAwait(false)];
		List<Partition> candidates = await ReadPartitionsAsync(connection, null, cancellationToken).ConfigureAwait(false);

		List<string> dropped = [];
		List<string> reattached = [];
		List<string> held = [];
		List<Exception> failures = [];

		// A pending detach comes first: PostgreSQL allows no other concurrent detach while there is one.
		foreach (string name in candidates
			.Where(partition => partition.IsDetached || partition.IsDetachPending || partition.IsRemovalOpen || expired.Contains(partition.Name))
			.OrderByDescending(static partition => partition.IsDetachPending)
			.ThenBy(static partition => partition.Name, StringComparer.Ordinal)
			.Select(static partition => partition.Name))
		{
			try
			{
				_ = await ScalarAsync(connection, LOCK_HOLDS, cancellationToken).ConfigureAwait(false);
				try
				{
					List<Partition> current = await ReadPartitionsAsync(connection, name, cancellationToken).ConfigureAwait(false);
					if (current.Count == 1)
					{
						await HandleAsync(connection, current[0], expired.Contains(name), dropped, reattached, held, cancellationToken).ConfigureAwait(false);
					}
				}
				finally
				{
					await UnlockAsync(connection, UNLOCK_HOLDS).ConfigureAwait(false);
				}
			}
			catch (NpgsqlException exception) when (!cancellationToken.IsCancellationRequested)
			{
				LogPartitionFailed(logger, name, exception);
				failures.Add(exception);
			}
		}

		return failures.Count == 0
			? new LogRetentionRunResult(false, dropped, reattached, held)
			: throw new InvalidOperationException(
				$"Retention could not handle {failures.Count} month(s); the next run tries again.",
				new AggregateException(failures));
	}

	private async Task HandleAsync(
		NpgsqlConnection connection,
		Partition partition,
		bool expired,
		List<string> dropped,
		List<string> reattached,
		List<string> held,
		CancellationToken cancellationToken)
	{
		string name = partition.Name;
		if (partition.IsDetached || partition.IsDetachPending)
		{
			if (partition.IsHeld || (partition.IsRemovalOpen && !expired))
			{
				if (!options.DryRun)
				{
					await FinalizeAsync(connection, partition, cancellationToken).ConfigureAwait(false);
					await AttachAsync(connection, name, cancellationToken).ConfigureAwait(false);
				}

				reattached.Add(name);
				LogReattached(logger, name, options.DryRun);
			}
			else if (partition.IsRemovalOpen)
			{
				if (!options.DryRun)
				{
					await FinalizeAsync(connection, partition, cancellationToken).ConfigureAwait(false);
					LogMonthCoverage? coverage = recorder is null
						? null
						: await LogRetirementRecorder.CheckAsync(connection, name, cancellationToken).ConfigureAwait(false);
					if (!await RetireAsync(connection, name, coverage, cancellationToken).ConfigureAwait(false))
					{
						reattached.Add(name);
						return;
					}
				}

				dropped.Add(name);
				LogDropped(logger, name, options.DryRun);
			}
			else
			{
				LogDetachedElsewhere(logger, name);
			}
		}
		else
		{
			// A removal is open, but the month is attached: the detach never happened. Closed before anything else, so
			// that a later detach by someone else is not taken for it.
			if (partition.IsRemovalOpen && !options.DryRun)
			{
				await RecordAsync(connection, name, LogPartitionAction.DetachAbandoned, null, cancellationToken).ConfigureAwait(false);
			}

			if (expired && partition.IsHeld)
			{
				held.Add(name);
			}
			else if (expired)
			{
				if (!options.DryRun)
				{
					LogMonthCoverage? coverage = recorder is null
						? null
						: await LogRetirementRecorder.CheckAsync(connection, name, cancellationToken).ConfigureAwait(false);
					if (coverage is { IsFull: false } && options.RequireCheckpointBeforeDrop)
					{
						LogNotCovered(logger, name, coverage.Rows - coverage.CoveredRows, coverage.DifferingWindows.Count);
						held.Add(name);
						return;
					}

					await DetachAsync(connection, name, cancellationToken).ConfigureAwait(false);
					if (!await RetireAsync(connection, name, coverage, cancellationToken).ConfigureAwait(false))
					{
						reattached.Add(name);
						return;
					}
				}

				dropped.Add(name);
				LogDropped(logger, name, options.DryRun);
			}
		}
	}

	// Drops a detached month and records its coverage; false when it was attached again instead, because it must be covered.
	private async Task<bool> RetireAsync(NpgsqlConnection connection, string name, LogMonthCoverage? coverage, CancellationToken cancellationToken)
	{
		if (recorder is not null && coverage is not null)
		{
			// Rows that arrived since the month was compared are not covered.
			long rows = await LogRetirementRecorder.CountAsync(connection, name, cancellationToken).ConfigureAwait(false);
			coverage = coverage with { Rows = rows };
			if (!coverage.IsFull && options.RequireCheckpointBeforeDrop)
			{
				LogNotCovered(logger, name, coverage.Rows - coverage.CoveredRows, coverage.DifferingWindows.Count);
				await AttachAsync(connection, name, cancellationToken).ConfigureAwait(false);
				return false;
			}

			await recorder.RecordAsync(connection, coverage, cancellationToken).ConfigureAwait(false);
		}

		await DropAsync(connection, name, cancellationToken).ConfigureAwait(false);
		return true;
	}

	private async Task DetachAsync(NpgsqlConnection connection, string name, CancellationToken cancellationToken)
	{
		await RecordAsync(connection, name, LogPartitionAction.DetachStarted, null, cancellationToken).ConfigureAwait(false);
		bool detached = false;
		try
		{
			await ExecuteAsync(connection, $"ALTER TABLE logging.logs DETACH PARTITION logging.{name} CONCURRENTLY", null, cancellationToken).ConfigureAwait(false);
			detached = true;
		}
		finally
		{
			if (!detached)
			{
				await AbandonIfAttachedAsync(connection, name).ConfigureAwait(false);
			}
		}
	}

	// A pending or finished detach stays open, for the next run to finish. When this fails too, the next run closes it.
	private async Task AbandonIfAttachedAsync(NpgsqlConnection connection, string name)
	{
		try
		{
			List<Partition> current = await ReadPartitionsAsync(connection, name, CancellationToken.None).ConfigureAwait(false);
			if (current is [{ IsDetached: false, IsDetachPending: false }])
			{
				await RecordAsync(connection, name, LogPartitionAction.DetachAbandoned, null, CancellationToken.None).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException)
		{
			// The failure of the detach is the one to report.
			LogPartitionFailed(logger, name, exception);
		}
	}

	private static async Task FinalizeAsync(NpgsqlConnection connection, Partition partition, CancellationToken cancellationToken)
	{
		if (partition.IsDetachPending)
		{
			await ExecuteAsync(connection, $"ALTER TABLE logging.logs DETACH PARTITION logging.{partition.Name} FINALIZE", null, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task AttachAsync(NpgsqlConnection connection, string name, CancellationToken cancellationToken)
	{
		DateOnly month = DateOnly.ParseExact(name.AsSpan("logs_".Length), "yyyy_MM", CultureInfo.InvariantCulture);
		string from = month.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
		string to = month.AddMonths(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

		NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
		await using (transaction.ConfigureAwait(false))
		{
			await ExecuteAsync(connection, $"ALTER TABLE logging.logs ATTACH PARTITION logging.{name} FOR VALUES FROM ('{from}T00:00:00+00') TO ('{to}T00:00:00+00')", transaction, cancellationToken).ConfigureAwait(false);
			await RecordAsync(connection, name, LogPartitionAction.Reattached, transaction, cancellationToken).ConfigureAwait(false);
			await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// The drop and its record commit together, so that no drop goes unrecorded.
	private async Task DropAsync(NpgsqlConnection connection, string name, CancellationToken cancellationToken)
	{
		NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
		await using (transaction.ConfigureAwait(false))
		{
			await ExecuteAsync(connection, $"DROP TABLE logging.{name}", transaction, cancellationToken).ConfigureAwait(false);
			await RecordAsync(connection, name, LogPartitionAction.Dropped, transaction, cancellationToken).ConfigureAwait(false);
			await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task RecordAsync(
		NpgsqlConnection connection,
		string name,
		LogPartitionAction action,
		NpgsqlTransaction? transaction,
		CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new("SELECT logging.fn_record_partition_history(@PARTITION, @ACTION, @ACTOR)", connection, transaction);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("PARTITION", name);
			_ = command.Parameters.AddWithValue("ACTION", action.ToString());
			_ = command.Parameters.AddWithValue("ACTOR", options.Actor);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<List<string>> ReadExpiredAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new("SELECT logging.fn_list_expired_partitions(@KEEP, @NOW)", connection);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("KEEP", options.KeepMonths);
			_ = command.Parameters.AddWithValue("NOW", timeProvider.GetUtcNow().UtcDateTime);

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<string> names = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					names.Add(reader.GetString(0));
				}

				return names;
			}
		}
	}

	private static async Task<List<Partition>> ReadPartitionsAsync(NpgsqlConnection connection, string? name, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(
			"SELECT partition_name, is_held, is_detached, is_detach_pending, is_removal_open FROM logging.fn_list_partitions(@PARTITION)",
			connection);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.Add(new NpgsqlParameter<string?>("PARTITION", NpgsqlTypes.NpgsqlDbType.Text) { TypedValue = name });

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<Partition> partitions = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					partitions.Add(new Partition(reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetBoolean(4)));
				}

				return partitions;
			}
		}
	}

	private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// No command timeout: lock_timeout bounds the waiting, and an attach may have to build an index.
	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, NpgsqlTransaction? transaction, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection, transaction) { CommandTimeout = 0 };
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// A broken connection has released its locks already.
	private static async Task UnlockAsync(NpgsqlConnection connection, string sql)
	{
		if (connection.State == System.Data.ConnectionState.Open)
		{
			_ = await ScalarAsync(connection, sql, CancellationToken.None).ConfigureAwait(false);
		}
	}

	[LocalizedLoggerMessage(LogLevel.Information, "Another retention run is active, so this one does nothing.")]
	private static partial void LogRunSkipped(ILogger logger);

	[LocalizedLoggerMessage(LogLevel.Information, "Retention drops {Partition} (dry run: {DryRun}).")]
	private static partial void LogDropped(ILogger logger, string partition, bool dryRun);

	[LocalizedLoggerMessage(LogLevel.Warning, "Retention attaches {Partition} again (dry run: {DryRun}).")]
	private static partial void LogReattached(ILogger logger, string partition, bool dryRun);

	[LocalizedLoggerMessage(LogLevel.Warning, "{Partition} is detached, but not by retention, so it is left as it is.")]
	private static partial void LogDetachedElsewhere(ILogger logger, string partition);

	[LocalizedLoggerMessage(LogLevel.Warning, "{Partition} is kept: {Rows} of its rows are not covered by checkpoints and {Windows} windows differ.")]
	private static partial void LogNotCovered(ILogger logger, string partition, long rows, int windows);

	[LocalizedLoggerMessage(LogLevel.Error, "Retention could not handle {Partition}.")]
	private static partial void LogPartitionFailed(ILogger logger, string partition, Exception exception);

	[LocalizedLoggerMessage(LogLevel.Error, "A retention run failed.")]
	private static partial void LogRunFailed(ILogger logger, Exception exception);

	private sealed record Partition(string Name, bool IsHeld, bool IsDetached, bool IsDetachPending, bool IsRemovalOpen);
}
