// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The <c>index-logs</c> command against a real server. A transaction that has written to the log table holds a concurrent
/// index build in its wait, which is how the tests look at a build that is under way.
/// </summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a literal of a test.")]
public sealed class LogIndexCommandTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>
{
	private const string INSERT =
		"INSERT INTO logging.logs (application_id, timestamp, level, message, exception) "
		+ "SELECT '11111111-2222-3333-4444-555555555555', t, 'Error', 'disk full', 'IOException' "
		+ "FROM unnest(ARRAY[now(), date_trunc('month', now()) - interval '1 day']) AS t";

	private const string INVALID_INDEXES = "SELECT count(*) FROM pg_catalog.pg_index WHERE NOT indisvalid";

	// The indexes of the partitions.
	private const string PARTITION_INDEXES =
		"SELECT count(*) FROM pg_partition_tree('logging.logs') AS t JOIN pg_index AS i ON i.indrelid = t.relid WHERE t.isleaf";

	private const string BUILD_WAITING =
		"SELECT count(*) FROM pg_catalog.pg_stat_activity WHERE datname = current_database() "
		+ "AND query LIKE 'CREATE INDEX CONCURRENTLY%' AND wait_event_type = 'Lock'";

	private const string FIRST_PARTITION =
		"SELECT relid::regclass::text FROM pg_partition_tree('logging.logs') WHERE isleaf ORDER BY 1 LIMIT 1";

	private const string UNATTACHED_INDEXES =
		"SELECT count(*) FROM pg_catalog.pg_index AS i JOIN pg_catalog.pg_class AS c ON c.oid = i.indexrelid "
		+ "WHERE c.relname LIKE '%_search' AND i.indrelid IN (SELECT relid FROM pg_partition_tree('logging.logs') WHERE isleaf) "
		+ "AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_inherits AS h WHERE h.inhrelid = c.oid)";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task IndexLogs_WhileBuilding_EntriesAreWrittenAndASecondRunIsRefusedAsync()
	{
		string database = await CreateAsync();
		NpgsqlConnection holder = await HoldAsync(database, INSERT);
		await using (holder.ConfigureAwait(true))
		{
			Task<ToolRun> first = RunAsync(database, Token);
			await WaitForBuildAsync(database).ConfigureAwait(true);

			await Sql.RunAsync(database, "SET lock_timeout = '2s'; " + INSERT, Token).ConfigureAwait(true);
			ToolRun second = await RunAsync(database, Token).ConfigureAwait(true);

			Assert.Equal(1, second.ExitCode);
			Assert.Contains("another index-logs", second.Error, StringComparison.Ordinal);
			await ExecuteAsync(holder, "COMMIT").ConfigureAwait(true);
			ToolRun run = await first.ConfigureAwait(true);
			Assert.Equal((0, string.Empty), (run.ExitCode, run.Error));
		}

		Assert.Equal(0L, await Sql.RunAsync(database, INVALID_INDEXES, Token).ConfigureAwait(true));
	}

	[Fact]
	public async Task IndexLogs_CancelledRun_TheNextRunDropsTheLeftoverAndBuildsItAsync()
	{
		string database = await CreateAsync();
		NpgsqlConnection holder = await HoldAsync(database, INSERT);
		await using (holder.ConfigureAwait(true))
		{
			using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
			Task<ToolRun> first = RunAsync(database, cancellation.Token);
			await WaitForBuildAsync(database).ConfigureAwait(true);

			await cancellation.CancelAsync().ConfigureAwait(true);
			ToolRun cancelled = await first.ConfigureAwait(true);

			Assert.Equal(130, cancelled.ExitCode);
			await ExecuteAsync(holder, "COMMIT").ConfigureAwait(true);
		}

		// The two parents and the leftover of the cancelled build.
		Assert.Equal(3L, await Sql.RunAsync(database, INVALID_INDEXES, Token).ConfigureAwait(true));

		ToolRun run = await RunAsync(database, Token).ConfigureAwait(true);

		Assert.Equal((0, string.Empty), (run.ExitCode, run.Error));
		Assert.Contains("dropping", run.Output, StringComparison.Ordinal);
		Assert.Equal(0L, await Sql.RunAsync(database, INVALID_INDEXES, Token).ConfigureAwait(true));
	}

	[Fact]
	public async Task IndexLogs_DryRunThenRunTwice_ChangesNothingThenBuildsEveryInvalidIndexAsync()
	{
		string database = await CreateAsync();

		// A later index of the same kind is built without a change to the command.
		await Sql.RunAsync(database, "CREATE INDEX idx_logging_logs_span ON ONLY logging.logs (span_id) WHERE span_id IS NOT NULL", Token).ConfigureAwait(true);
		long before = (long)(await Sql.RunAsync(database, PARTITION_INDEXES, Token).ConfigureAwait(true))!;
		long partitions = (long)(await Sql.RunAsync(database, "SELECT count(*) FROM pg_partition_tree('logging.logs') WHERE isleaf", Token).ConfigureAwait(true))!;

		ToolRun dryRun = await RunAsync(database, Token, "--dry-run").ConfigureAwait(true);

		Assert.Equal((0, string.Empty), (dryRun.ExitCode, dryRun.Error));
		Assert.Equal(3 * partitions, dryRun.Output.Split('\n').Count(static line => line.StartsWith("would build ", StringComparison.Ordinal)));
		Assert.Equal(before, await Sql.RunAsync(database, PARTITION_INDEXES, Token).ConfigureAwait(true));
		Assert.Equal(3L, await Sql.RunAsync(database, INVALID_INDEXES, Token).ConfigureAwait(true));

		ToolRun run = await RunAsync(database, Token).ConfigureAwait(true);
		ToolRun again = await RunAsync(database, Token).ConfigureAwait(true);

		Assert.Equal((0, string.Empty), (run.ExitCode, run.Error));
		Assert.Equal(before + (3 * partitions), await Sql.RunAsync(database, PARTITION_INDEXES, Token).ConfigureAwait(true));
		Assert.Equal(0L, await Sql.RunAsync(database, INVALID_INDEXES, Token).ConfigureAwait(true));
		Assert.Equal((0, "No indexes to build.\n", string.Empty), (again.ExitCode, again.Output, again.Error));
	}

	// The index on arrival time, left unbuilt on a large table, is completed like the search indexes.
	[Fact]
	public async Task IndexLogs_ArrivalTimeIndexLeftToBuild_IsBuiltAsync()
	{
		string database = await CreateAsync();
		await Sql.RunAsync(
			database,
			"DROP INDEX logging.idx_logging_logs_created_at; CREATE INDEX idx_logging_logs_created_at ON ONLY logging.logs (created_at, id)",
			Token).ConfigureAwait(true);

		ToolRun run = await RunAsync(database, Token).ConfigureAwait(true);

		Assert.Equal((0, string.Empty), (run.ExitCode, run.Error));
		Assert.Contains("_created_at", run.Output, StringComparison.Ordinal);
		Assert.Equal(0L, await Sql.RunAsync(database, INVALID_INDEXES, Token).ConfigureAwait(true));
	}

	// Attaching needs the index of the table to itself, which a transaction that has read the table holds for itself.
	[Fact]
	public async Task IndexLogs_AttachBlockedByAReader_IsRetriedAsync()
	{
		string database = await CreateAsync();
		NpgsqlConnection reader = await HoldAsync(database, "SELECT count(*) FROM logging.logs WHERE message = 'x'");
		await using (reader.ConfigureAwait(true))
		{
			Task<ToolRun> running = RunAsync(database, Token);
			await Task.Delay(TimeSpan.FromSeconds(5), Token).ConfigureAwait(true);
			Assert.False(running.IsCompleted);

			// A write is not held up by the waiting attach.
			await Sql.RunAsync(database, "SET lock_timeout = '10s'; " + INSERT, Token).ConfigureAwait(true);
			await ExecuteAsync(reader, "COMMIT").ConfigureAwait(true);
			ToolRun run = await running.ConfigureAwait(true);

			Assert.Equal((0, string.Empty), (run.ExitCode, run.Error));
		}

		Assert.Equal(0L, await Sql.RunAsync(database, INVALID_INDEXES, Token).ConfigureAwait(true));
	}

	// Someone else can index a partition between the moment the run lists its work and the moment it attaches.
	[Fact]
	public async Task IndexLogs_PartitionIndexAttachedByAnotherMeanwhile_IsDoneAsync()
	{
		string database = await CreateAsync();
		string partition = (string)(await Sql.RunAsync(database, FIRST_PARTITION, Token).ConfigureAwait(true))!;
		bool attached = false;
		LogIndexRunner runner = new(database);

		string? failure = await runner.RunAsync(
			dryRun: false,
			line =>
			{
				if (!attached && line.StartsWith("building ", StringComparison.Ordinal) && line.Contains(partition, StringComparison.Ordinal))
				{
					attached = true;
					string method = line.Contains("exception", StringComparison.Ordinal)
						? "(to_tsvector('simple', left(exception, 100000))) WHERE exception IS NOT NULL"
						: "(to_tsvector('simple', left(message, 100000)))";
					string parent = line.Contains("exception", StringComparison.Ordinal)
						? "idx_logging_logs_exception_search"
						: "idx_logging_logs_message_search";
					Sql.RunAsync(
						database,
						$"CREATE INDEX other_index ON {partition} USING gin {method}; ALTER INDEX logging.{parent} ATTACH PARTITION logging.other_index",
						Token).GetAwaiter().GetResult();
				}
			},
			Token).ConfigureAwait(true);

		Assert.True(attached);
		Assert.Null(failure);
		Assert.Equal(0L, await Sql.RunAsync(database, INVALID_INDEXES, Token).ConfigureAwait(true));

		// The copy the run built itself is not left behind.
		Assert.Equal(0L, await Sql.RunAsync(database, UNATTACHED_INDEXES, Token).ConfigureAwait(true));
	}

	private static async Task<NpgsqlConnection> HoldAsync(string database, string sql)
	{
		NpgsqlConnection connection = new(database);
		await connection.OpenAsync(Token).ConfigureAwait(true);
		await ExecuteAsync(connection, "BEGIN; " + sql).ConfigureAwait(true);

		return connection;
	}

	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(true))
		{
			await command.ExecuteNonQueryAsync(Token).ConfigureAwait(true);
		}
	}

	private static async Task WaitForBuildAsync(string database)
	{
		for (int attempt = 0; attempt < 300; attempt++)
		{
			if (await Sql.RunAsync(database, BUILD_WAITING, Token).ConfigureAwait(true) is > 0L)
			{
				return;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(100), Token).ConfigureAwait(true);
		}

		throw new TimeoutException("No concurrent index build is waiting.");
	}

	private static async Task<ToolRun> RunAsync(string database, CancellationToken cancellationToken, params string[] options)
	{
		using MemoryStream output = new();
		using MemoryStream error = new();
		int exitCode = await Task.Run(
			() => DatabaseApplication.RunAsync(["index-logs", "--connection", database, .. options], null, output, error, cancellationToken),
			Token).ConfigureAwait(true);

		return new ToolRun(exitCode, Encoding.UTF8.GetString(output.ToArray()), Encoding.UTF8.GetString(error.ToArray()));
	}

	// The schema as a large table is left by the search script: the two indexes of the table exist and no partition has them.
	private async Task<string> CreateAsync()
	{
		string database = await server.CreateDatabaseAsync(Token).ConfigureAwait(true);
		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--schema", "logging").ConfigureAwait(true);
		Assert.Equal((0, string.Empty), (apply.ExitCode, apply.Error));
		await Sql.RunAsync(
			database,
			"DROP INDEX logging.idx_logging_logs_message_search, logging.idx_logging_logs_exception_search; "
			+ "CREATE INDEX idx_logging_logs_message_search ON ONLY logging.logs USING gin (to_tsvector('simple', left(message, 100000))); "
			+ "CREATE INDEX idx_logging_logs_exception_search ON ONLY logging.logs USING gin (to_tsvector('simple', left(exception, 100000))) WHERE exception IS NOT NULL; "
			+ INSERT,
			Token).ConfigureAwait(true);

		return database;
	}
}
