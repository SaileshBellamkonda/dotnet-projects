// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Pins the monthly partitioning of <c>logging.logs</c>: its shape, the partitions the script and
/// <c>logging.sp_ensure_partitions</c> create, what a role holding only the documented grants can do, and that a stored
/// entry can be neither updated nor deleted.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement in this file is fixed text; nothing is user input.")]
public sealed class LoggingPartitionTests(LogMgmtPostgreSqlContainerFixture fixture)
{
	private const string CHECK_VIOLATION = "23514";
	private const string INVALID_PARAMETER_VALUE = "22023";
	private const string INSUFFICIENT_PRIVILEGE = "42501";

	private const string INSERT_FIVE_YEARS_BACK = """
		INSERT INTO logging.logs (application_id, timestamp, level, message)
		VALUES (uuid_generate_v4(), now() - INTERVAL '5 years', 'Information', 'too old')
		""";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Logs_IsRangePartitionedOnTimestamp()
	{
		string? strategy = await ScalarAsync<string>("""
			SELECT p.partstrat::TEXT || ' ' || a.attname::TEXT
			FROM pg_catalog.pg_partitioned_table p
			JOIN pg_catalog.pg_attribute a ON a.attrelid = p.partrelid AND a.attnum = p.partattrs[0]
			WHERE p.partrelid = 'logging.logs'::REGCLASS
			""");

		Assert.Equal("r timestamp", strategy);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PrimaryKey_IncludesThePartitionKey()
	{
		string? definition = await ScalarAsync<string>(
			"SELECT pg_get_constraintdef(oid) FROM pg_catalog.pg_constraint WHERE conrelid = 'logging.logs'::REGCLASS AND conname = 'pk_logs'");

		Assert.Equal("PRIMARY KEY (id, \"timestamp\")", definition);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Script_CreatesTheCurrentMonthAndTheNextThree_OwnedByTheOwnerRole()
	{
		long partitions = await ScalarAsync<long>("""
			SELECT count(*)
			FROM generate_series(0, 3) AS m(months)
			JOIN pg_catalog.pg_class c
				ON c.oid = to_regclass('logging.logs_' || to_char(date_trunc('month', now() AT TIME ZONE 'UTC') + make_interval(months => m.months), 'YYYY_MM'))
			JOIN pg_catalog.pg_inherits i ON i.inhrelid = c.oid AND i.inhparent = 'logging.logs'::REGCLASS
			WHERE pg_get_userbyid(c.relowner) = 'goldbull_owner'
			""");

		Assert.Equal(4L, partitions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EnsurePartitions_CalledConcurrentlyAndAgain_CreatesEachMonthOnce()
	{
		const string call = "CALL logging.sp_ensure_partitions(1, 24)";

		await Task.WhenAll(Enumerable.Range(0, 8)
			.Select(_ => Task.Run(() => ExecuteAsync(call), TestContext.Current.CancellationToken)));
		await ExecuteAsync(call);

		long months = await ScalarAsync<long>("""
			SELECT count(*)
			FROM generate_series(-1, 24) AS m(months)
			WHERE to_regclass('logging.logs_' || to_char(date_trunc('month', now() AT TIME ZONE 'UTC') + make_interval(months => m.months), 'YYYY_MM')) IS NOT NULL
			""");
		Assert.Equal(26L, months);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EnsurePartitions_WithNothingMissing_TakesNoExclusiveLockOnTheTable()
	{
		// The procedure does not commit, so its locks are still held, and visible, inside the surrounding transaction.
		long locks = await ScalarAsync<long>("""
			BEGIN;
			CALL logging.sp_ensure_partitions();
			SELECT count(*) FROM pg_catalog.pg_locks
			WHERE pid = pg_backend_pid() AND relation = 'logging.logs'::REGCLASS AND mode = 'AccessExclusiveLock';
			""");

		Assert.Equal(0L, locks);
	}

	[Theory]
	[InlineData("NULL, 3")]
	[InlineData("1, NULL")]
	[InlineData("-1, 3")]
	[InlineData("1, 61")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EnsurePartitions_RejectsAWindowOutsideZeroToSixtyMonths(string arguments)
	{
		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync($"CALL logging.sp_ensure_partitions({arguments})"));

		Assert.Equal(INVALID_PARAMETER_VALUE, exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Insert_ForAMonthWithoutAPartition_FailsWithACheckViolationThatNamesNoConstraint()
	{
		// The writer tells a missing partition from a failed CHECK by the missing constraint name.
		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(INSERT_FIVE_YEARS_BACK));

		Assert.Equal(CHECK_VIOLATION, exception.SqlState);
		Assert.Null(exception.ConstraintName);
		Assert.Equal("logs", exception.TableName);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Schema_DoesNotUsePgPartman()
	{
		Assert.Equal(0L, await ScalarAsync<long>("SELECT count(*) FROM pg_catalog.pg_extension WHERE extname = 'pg_partman'"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplicationRole_WithTheDocumentedGrants_CanWriteReadAndEnsurePartitions()
	{
		const string sql = """
			BEGIN;
			CREATE ROLE log_writer_probe NOLOGIN;
			GRANT USAGE ON SCHEMA logging TO log_writer_probe;
			GRANT INSERT, SELECT ON logging.logs TO log_writer_probe;
			GRANT EXECUTE ON PROCEDURE logging.sp_ensure_partitions(INTEGER, INTEGER) TO log_writer_probe;
			SET LOCAL ROLE log_writer_probe;
			CALL logging.sp_ensure_partitions(1, 3);
			INSERT INTO logging.logs (application_id, timestamp, level, message)
			VALUES ('11111111-1111-1111-1111-111111111111', now(), 'Information', 'least privilege');
			SELECT count(*) FROM logging.logs WHERE application_id = '11111111-1111-1111-1111-111111111111';
			""";

		// The connection closes without a commit, which removes the role and the row again.
		Assert.Equal(1L, await ScalarAsync<long>(sql));
	}

	[Theory]
	[InlineData("UPDATE logging.logs SET message = 'changed' WHERE application_id = '{0}'")]
	[InlineData("DELETE FROM logging.logs WHERE application_id = '{0}'")]
	[InlineData("SET ROLE goldbull_owner; UPDATE logging.logs SET message = 'changed' WHERE application_id = '{0}'")]
	[InlineData("SET ROLE goldbull_owner; DELETE FROM logging.logs WHERE application_id = '{0}'")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StoredEntry_CannotBeChangedThroughTheTable(string statement)
	{
		Guid applicationId = Guid.NewGuid();
		await InsertEntryAsync(applicationId, monthsAgo: 0);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync(string.Format(CultureInfo.InvariantCulture, statement, applicationId)));

		Assert.Equal(INSUFFICIENT_PRIVILEGE, exception.SqlState);
	}

	[Theory]
	[InlineData("UPDATE {0} SET message = 'changed' WHERE application_id = '{1}'", 0)]
	[InlineData("DELETE FROM {0} WHERE application_id = '{1}'", 0)]
	[InlineData("UPDATE {0} SET message = 'changed' WHERE application_id = '{1}'", 5)]
	[InlineData("DELETE FROM {0} WHERE application_id = '{1}'", 5)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StoredEntry_CannotBeChangedThroughItsPartition_AlsoOneCreatedLater(string statement, int monthsAgo)
	{
		// The script creates the current month; five months ago exists only after this later call.
		await ExecuteAsync("CALL logging.sp_ensure_partitions(5, 3)");
		Guid applicationId = Guid.NewGuid();
		string partition = await InsertEntryAsync(applicationId, monthsAgo);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync(string.Format(CultureInfo.InvariantCulture, statement, partition, applicationId)));

		Assert.Equal(INSUFFICIENT_PRIVILEGE, exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Retention_OfAWholeMonthByTheOwner_IsNotStoppedByTheTrigger()
	{
		// Eight months ago is a month no other test writes into.
		await ExecuteAsync("CALL logging.sp_ensure_partitions(8, 3)");
		string partition = await InsertEntryAsync(Guid.NewGuid(), monthsAgo: 8);

		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
		await using (connection.ConfigureAwait(true))
		{
			// One command each: DETACH ... CONCURRENTLY is not allowed in the transaction a batch would form.
			foreach (string statement in new[]
			{
				"SET ROLE goldbull_owner",
				$"ALTER TABLE logging.logs DETACH PARTITION {partition} CONCURRENTLY",
				$"DROP TABLE {partition}",
			})
			{
				NpgsqlCommand command = new(statement, connection);
				await using (command.ConfigureAwait(true))
				{
					await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
				}
			}
		}

		Assert.True(await ScalarAsync<bool>($"SELECT to_regclass('{partition}') IS NULL"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LevelIndex_IsAPartialIndexOverErrorsByTime()
	{
		string? definition = await ScalarAsync<string>(
			"SELECT indexdef FROM pg_catalog.pg_indexes WHERE schemaname = 'logging' AND indexname = 'idx_logging_logs_level_timestamp'");
		long replaced = await ScalarAsync<long>(
			"SELECT count(*) FROM pg_catalog.pg_indexes WHERE schemaname = 'logging' AND indexname = 'idx_logging_logs_level'");

		Assert.NotNull(definition);
		Assert.Contains("(level, \"timestamp\" DESC)", definition, StringComparison.Ordinal);
		Assert.Contains("WHERE (level = ANY (ARRAY['Error'::text, 'Critical'::text]))", definition, StringComparison.Ordinal);
		Assert.Equal(0L, replaced);
	}

	/// <summary>Stores one entry dated the given number of months ago and returns the partition that holds it.</summary>
	private async Task<string> InsertEntryAsync(Guid applicationId, int monthsAgo)
	{
		string? partition = await ScalarAsync<string>(string.Format(
			CultureInfo.InvariantCulture,
			"""
			INSERT INTO logging.logs (application_id, timestamp, level, message)
			VALUES ('{0}', now() - make_interval(months => {1}), 'Error', 'stored')
			RETURNING tableoid::REGCLASS::TEXT
			""",
			applicationId,
			monthsAgo)).ConfigureAwait(false);

		return Assert.IsType<string>(partition);
	}

	private async Task ExecuteAsync(string sql)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<T?> ScalarAsync<T>(string sql)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			return (T?)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}
}
