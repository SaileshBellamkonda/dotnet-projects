// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

internal sealed partial class PostgreSqlWorkflowStore
{
	#region Partition maintenance

	/// <summary>
	/// Finalizes any <c>DETACH PARTITION ... CONCURRENTLY</c> that was interrupted mid-detach (still attached,
	/// but marked pending in <c>pg_inherits.inhdetachpending</c>) — an interrupted detach blocks all further
	/// concurrent detaches until finalized.
	/// </summary>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>The first refusal for lack of privilege, or <see langword="null"/>.</returns>
	private async Task<PartitionMaintenanceRefusedException?> FinalizePendingDetachesAsync(CancellationToken cancellationToken)
	{
		const string sql = """
			SELECT P.RELNAME AS PARENT_NAME, C.RELNAME AS PARTITION_NAME
			FROM PG_INHERITS I
			JOIN PG_CLASS C ON I.INHRELID = C.OID
			JOIN PG_CLASS P ON I.INHPARENT = P.OID
			JOIN PG_NAMESPACE N ON C.RELNAMESPACE = N.OID
			WHERE N.NSPNAME = 'workflow' AND I.INHDETACHPENDING = TRUE
			""";

		List<(string ParentName, string PartitionName)> pending = [];
		await foreach ((string parentName, string partitionName) in DataSource.ExecuteReaderStreamAsync(
			sql,
			record => Task.FromResult((record.GetFieldValue<string>(0), record.GetFieldValue<string>(1))),
			cancellationToken: cancellationToken).ConfigureAwait(false))
		{
			pending.Add((parentName, partitionName));
		}

		PartitionMaintenanceRefusedException? refused = null;
		foreach ((string parentName, string partitionName) in pending)
		{
			if (!PostgreSqlIdentifiers.IsPartition(parentName, partitionName))
			{
				Logger.LogWorkflowStoreForeignPartitionSkipped(partitionName);
				continue;
			}

			try
			{
				await PartitionDdlDataSource.ExecuteNonQueryAsync(
					$"ALTER TABLE {PostgreSqlIdentifiers.PartitionedTable(parentName)} DETACH PARTITION {PostgreSqlIdentifiers.Partition(partitionName)} FINALIZE;",
					cancellationToken: cancellationToken).ConfigureAwait(false);
			}
			catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
			{
				PartitionMaintenanceRefusedException refusal = Refused(partitionName, ex);
				refused ??= refusal;
			}
			catch (Exception ex) when (ex is PostgresException or NpgsqlException)
			{
				Logger.LogWorkflowStorePartitionMaintenanceFailed(partitionName, ex);
			}
		}

		return refused;
	}

	/// <summary>
	/// Drops any <c>EXECUTIONS_*</c>/<c>HISTORY_*</c> table already fully detached (per <c>WORKFLOW.FN_LIST_ORPHANED_PARTITIONS</c>)
	/// but never dropped — the signature of a crash between <c>DETACH</c> completing and <c>DROP TABLE</c> running.
	/// </summary>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>The first refusal for lack of privilege, or <see langword="null"/>.</returns>
	private async Task<PartitionMaintenanceRefusedException?> DropOrphanedPartitionsAsync(CancellationToken cancellationToken)
	{
		List<string> orphaned = [];
		await foreach (string tableName in DataSource.ExecuteReaderStreamAsync(
			"SELECT * FROM WORKFLOW.FN_LIST_ORPHANED_PARTITIONS()",
			record => Task.FromResult(record.GetFieldValue<string>(0)),
			cancellationToken: cancellationToken).ConfigureAwait(false))
		{
			orphaned.Add(tableName);
		}

		PartitionMaintenanceRefusedException? refused = null;
		foreach (string tableName in orphaned)
		{
			try
			{
				await PartitionDdlDataSource.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {PostgreSqlIdentifiers.Partition(tableName)};", cancellationToken: cancellationToken).ConfigureAwait(false);
			}
			catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
			{
				PartitionMaintenanceRefusedException refusal = Refused(tableName, ex);
				refused ??= refusal;
			}
			catch (Exception ex) when (ex is PostgresException or NpgsqlException)
			{
				Logger.LogWorkflowStorePartitionMaintenanceFailed(tableName, ex);
			}
		}

		return refused;
	}

	/// <summary>
	/// Purges the genuinely idle/terminal <c>INSTANCES</c> rows in every partition <c>WORKFLOW.FN_LIST_DROPPABLE_PARTITIONS</c>
	/// reports as past the configured retention window, then detaches and drops that month's partitions once none remain.
	/// </summary>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <remarks>
	/// A partition whose purge fails is skipped for this pass rather than dropped anyway — dropping it with
	/// unpurged <c>INSTANCES</c> rows still in range is exactly the orphan this ordering exists to prevent. The
	/// next maintenance pass retries it from <c>FN_LIST_DROPPABLE_PARTITIONS</c> fresh.
	/// <para>
	/// The history month is dropped only when the executions month is gone or was detached just now: dropping it under
	/// executions rows that stay would leave them without their history. A month that has only one of the two partitions,
	/// as a round that ended between the drops leaves it, has that one dropped.
	/// </para>
	/// </remarks>
	/// <returns>The first refusal for lack of privilege, or <see langword="null"/>.</returns>
	private async Task<PartitionMaintenanceRefusedException?> DropRetentionEligiblePartitionsAsync(CancellationToken cancellationToken)
	{
		List<(string Suffix, DateTime LowerBound, DateTime UpperBound, bool HasExecutions, bool HasHistory)> months = [];
		await foreach ((string, DateTime, DateTime, bool, bool) month in DataSource.ExecuteReaderStreamAsync(
			"SELECT * FROM WORKFLOW.FN_LIST_DROPPABLE_PARTITIONS(@P_RETENTION)",
			record => Task.FromResult((
				record.GetFieldValue<string>(record.GetOrdinal("partition_suffix")),
				record.GetFieldValue<DateTime>(record.GetOrdinal("partition_lower_bound")),
				record.GetFieldValue<DateTime>(record.GetOrdinal("partition_upper_bound")),
				record.GetFieldValue<bool>(record.GetOrdinal("has_executions_partition")),
				record.GetFieldValue<bool>(record.GetOrdinal("has_history_partition")))),
			parameterConfigurator: parameters => parameters.AddWithValue("P_RETENTION", Options.PartitionRetention),
			cancellationToken: cancellationToken).ConfigureAwait(false))
		{
			months.Add(month);
		}

		PartitionMaintenanceRefusedException? refused = null;
		foreach ((string suffix, DateTime lowerBound, DateTime upperBound, bool hasExecutions, bool hasHistory) in months)
		{
			if (!await PurgePartitionInstancesAsync(suffix, lowerBound, upperBound, cancellationToken).ConfigureAwait(false))
			{
				continue;
			}

			if (hasExecutions)
			{
				(bool detached, PartitionMaintenanceRefusedException? executionsRefusal) = await DetachAndDropAsync("executions", suffix, cancellationToken).ConfigureAwait(false);
				refused ??= executionsRefusal;
				if (!detached)
				{
					continue;
				}
			}

			if (hasHistory)
			{
				(_, PartitionMaintenanceRefusedException? historyRefusal) = await DetachAndDropAsync("history", suffix, cancellationToken).ConfigureAwait(false);
				refused ??= historyRefusal;
			}
		}

		return refused;
	}

	/// <summary>
	/// Purges every genuinely idle/terminal <c>INSTANCES</c> row (and its <c>MESSAGES</c>/<c>STEP_MESSAGES</c>) whose
	/// current execution falls in <c>[lowerBound, upperBound)</c>, one <see cref="PostgreSqlWorkflowStoreOptions.PartitionPurgeBatchSize"/>
	/// batch at a time, until none remain.
	/// </summary>
	/// <param name="suffix">The partition's suffix, for diagnostics only.</param>
	/// <param name="lowerBound">The partition's inclusive lower bound.</param>
	/// <param name="upperBound">The partition's exclusive upper bound.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns><see langword="true"/> if no <c>INSTANCES</c> row is left in the range; <see langword="false"/> if one is, because it was in use or is not finished, or if a batch failed.</returns>
	private async Task<bool> PurgePartitionInstancesAsync(string suffix, DateTime lowerBound, DateTime upperBound, CancellationToken cancellationToken)
	{
		const string sql = "CALL WORKFLOW.SP_PURGE_PARTITION_INSTANCES(@P_LOWER_BOUND, @P_UPPER_BOUND, @P_LIMIT, 0, FALSE)";

		while (true)
		{
			(int DeletedCount, bool HasRemaining) batch;
			try
			{
				batch = await DataSource.ExecuteReaderFirstAsync(
					sql,
					record => Task.FromResult((record.GetFieldValue<int>(0), record.GetFieldValue<bool>(1))),
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("P_LOWER_BOUND", AsUtc(lowerBound));
						parameters.AddWithValue("P_UPPER_BOUND", AsUtc(upperBound));
						parameters.AddWithValue("P_LIMIT", Options.PartitionPurgeBatchSize);
					},
					cancellationToken: cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is PostgresException or NpgsqlException)
			{
				Logger.LogWorkflowStorePartitionMaintenanceFailed(suffix, ex);
				return false;
			}

			if (batch.DeletedCount == 0)
			{
				// A row skipped because it was in use keeps its partition for a later round.
				return !batch.HasRemaining;
			}
		}
	}

	/// <summary>
	/// Deletes every <c>INSTANCES</c> row <c>WORKFLOW.SP_DELETE_HEADLESS_INSTANCES</c> reports as headless — orphaned
	/// by a partition drop that predates <c>SP_PURGE_PARTITION_INSTANCES</c> — one batch at a time, until none remain.
	/// </summary>
	/// <remarks>
	/// The calls of a round pass <c>P_FULL</c> alike: true when this store has completed no full pass yet or 24 hours
	/// have gone by on <see cref="TimeProvider"/> since the last one, which reads every instance, and false otherwise,
	/// which reads only the creation times no attached partition covers. A month that was dropped and created again has
	/// a partition but none of its executions, so only a full pass finds its orphans. The time of a full pass is kept
	/// only when its batch loop ended without an error, and it is kept in this object, so a restart makes a full pass
	/// again.
	/// </remarks>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	private async Task DeleteHeadlessInstancesAsync(CancellationToken cancellationToken)
	{
		const string sql = "CALL WORKFLOW.SP_DELETE_HEADLESS_INSTANCES(@P_LIMIT, 0, @P_FULL)";

		DateTimeOffset roundStartedAt = TimeProvider.GetUtcNow();
		long lastFullPass = Interlocked.Read(ref _lastFullHeadlessPassUtcTicks);
		bool full = lastFullPass == NO_FULL_HEADLESS_PASS
			|| roundStartedAt - new DateTimeOffset(lastFullPass, TimeSpan.Zero) >= _fullHeadlessPassInterval;

		while (true)
		{
			int deletedCount;
			try
			{
				deletedCount = await DataSource.ExecuteReaderFirstAsync(
					sql,
					record => Task.FromResult(record.GetFieldValue<int>(0)),
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("P_LIMIT", Options.PartitionPurgeBatchSize);
						parameters.AddWithValue("P_FULL", full);
					},
					cancellationToken: cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is PostgresException or NpgsqlException)
			{
				Logger.LogWorkflowStorePartitionMaintenanceFailed("headless-instances", ex);
				return;
			}

			if (deletedCount == 0)
			{
				if (full)
				{
					_ = Interlocked.Exchange(ref _lastFullHeadlessPassUtcTicks, roundStartedAt.UtcTicks);
				}

				return;
			}
		}
	}

	/// <summary>
	/// Detaches (concurrently) and drops one partition table.
	/// </summary>
	/// <param name="parentTable">The unqualified parent table name (<c>executions</c> or <c>history</c>), in lower case as the catalog holds it.</param>
	/// <param name="suffix">The partition's month suffix.</param>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <returns>
	/// Whether the partition was detached, which holds even when the drop after it failed, and the refusal for lack of
	/// privilege or <see langword="null"/>.
	/// </returns>
	private async Task<(bool Detached, PartitionMaintenanceRefusedException? Refusal)> DetachAndDropAsync(string parentTable, string suffix, CancellationToken cancellationToken)
	{
		string partitionTable = $"{parentTable}_{suffix}";
		bool detached = false;
		try
		{
			await PartitionDdlDataSource.ExecuteNonQueryAsync(
				$"ALTER TABLE {PostgreSqlIdentifiers.PartitionedTable(parentTable)} DETACH PARTITION {PostgreSqlIdentifiers.Partition(partitionTable)} CONCURRENTLY;",
				cancellationToken: cancellationToken).ConfigureAwait(false);
			detached = true;
			await PartitionDdlDataSource.ExecuteNonQueryAsync(
				$"DROP TABLE IF EXISTS {PostgreSqlIdentifiers.Partition(partitionTable)};",
				cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
		{
			return (detached, Refused(partitionTable, ex));
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			Logger.LogWorkflowStorePartitionMaintenanceFailed(partitionTable, ex);
		}

		return (detached, null);
	}

	/// <summary>Gets the data source the partition maintenance statements run on.</summary>
	private NpgsqlDataSource PartitionDdlDataSource => MaintenanceDataSource ?? DataSource;

	/// <summary>Logs a partition statement the database refused, and builds the exception the round ends with.</summary>
	/// <param name="partitionName">The partition the statement was about.</param>
	/// <param name="exception">The refusal.</param>
	/// <returns>The exception.</returns>
	private PartitionMaintenanceRefusedException Refused(string partitionName, PostgresException exception)
	{
		Logger.LogWorkflowStorePartitionMaintenanceRefused(partitionName, exception);

		string connection = MaintenanceDataSource is null
			? "the store's own data source, because no maintenance data source is registered"
			: "the maintenance data source";
		return new PartitionMaintenanceRefusedException(
			$"Partition maintenance was refused permission to detach or drop workflow.{partitionName}. The role of the maintenance connection "
			+ $"({connection}) must be a member of goldbull_owner: {exception.MessageText}",
			exception.SqlState,
			exception);
	}

	#endregion
}
