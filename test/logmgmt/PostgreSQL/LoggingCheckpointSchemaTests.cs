// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>The checkpoint script of the <c>logging</c> schema: its tables and the deferred arrival time index.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a literal of a test.")]
public sealed class LoggingCheckpointSchemaTests(LogMgmtPostgreSqlContainerFixture fixture) : IAsyncDisposable
{
	private const string VALID_PARENT =
		"SELECT count(*) FROM pg_index WHERE indexrelid = to_regclass('logging.idx_logging_logs_created_at') AND indisvalid";

	private const string UNINDEXED =
		"SELECT count(*) FROM pg_partition_tree('logging.logs') AS t WHERE t.isleaf AND NOT EXISTS ("
		+ "SELECT 1 FROM pg_index AS i JOIN pg_inherits AS h ON h.inhrelid = i.indexrelid "
		+ "WHERE i.indrelid = t.relid AND i.indisvalid AND h.inhparent = to_regclass('logging.idx_logging_logs_created_at'))";

	private const string RECORD =
		"INSERT INTO logging.checkpoints (sequence, kind, range_to, partitions, format_version, key_id, signature) "
		+ "VALUES (1, 'Window', now(), '[]', 1, 'k', 's');"
		+ "INSERT INTO logging.exports (destination, received_from, received_to, entry_count, actor) VALUES ('siem', now(), now(), 1, 'alice')";

	private readonly List<ScratchDatabase> _databases = [];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (ScratchDatabase database in _databases)
		{
			await database.DisposeAsync().ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Script_AppliedTwice_IndexesEveryPartitionAsync()
	{
		ScratchDatabase database = await CreateAsync(5);
		await ApplyAsync(database);

		Assert.Equal(5, await ScalarAsync(database, "SELECT logging.get_version()"));
		Assert.Equal(1L, await ScalarAsync(database, VALID_PARENT));
		Assert.Equal(0L, await ScalarAsync(database, UNINDEXED));
	}

	[Fact]
	public async Task Script_LargeTable_IndexesOnlyEmptyPartitionsAsync()
	{
		ScratchDatabase database = await CreateAsync(4);
		await RunAsync(
			database,
			"INSERT INTO logging.logs (application_id, timestamp, level, message) "
			+ "SELECT '11111111-2222-3333-4444-555555555555', now(), 'Information', repeat(md5(g::text), 32) "
			+ "FROM generate_series(1, 40000) AS g");

		await ApplyAsync(database);
		await RunAsync(
			database,
			"CREATE TABLE logging.logs_2020_01 PARTITION OF logging.logs FOR VALUES FROM ('2020-01-01+00') TO ('2020-02-01+00')");

		Assert.Equal(0L, await ScalarAsync(database, VALID_PARENT));
		// Only the partition with rows; also a partition made later has the index.
		Assert.Equal(1L, await ScalarAsync(database, UNINDEXED));
	}

	[Theory]
	[InlineData("UPDATE logging.checkpoints SET signature = 'x'")]
	[InlineData("DELETE FROM logging.checkpoints")]
	[InlineData("TRUNCATE logging.checkpoints")]
	[InlineData("UPDATE logging.exports SET entry_count = 2")]
	[InlineData("DELETE FROM logging.exports")]
	[InlineData("TRUNCATE logging.exports")]
	public async Task Records_CannotBeChangedAsync(string statement)
	{
		ScratchDatabase database = await CreateAsync(5);
		await RunAsync(database, RECORD);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database, statement));

		Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
	}

	[Fact]
	public async Task Checkpoint_WithATakenSequence_IsRefusedAsync()
	{
		ScratchDatabase database = await CreateAsync(5);
		await RunAsync(database, RECORD);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database, RECORD));

		Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
	}

	private async Task<ScratchDatabase> CreateAsync(int loggingVersion)
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		_databases.Add(database);
		await SchemaScripts.InstallLoggingAsync(database.DataSource, loggingVersion, Token).ConfigureAwait(true);

		return database;
	}

	private static async Task ApplyAsync(ScratchDatabase database)
	{
		(int _, string path) = SchemaScripts.List("logging").Single(static script => script.Number == 5);
		await RunAsync(database, await File.ReadAllTextAsync(path, Token).ConfigureAwait(true)).ConfigureAwait(true);
	}

	private static async Task RunAsync(ScratchDatabase database, string sql)
		=> await SchemaScripts.RunAsync(database.DataSource, sql, Token).ConfigureAwait(true);

	private static async Task<object?> ScalarAsync(ScratchDatabase database, string sql)
	{
		NpgsqlCommand command = database.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(true))
		{
			return await command.ExecuteScalarAsync(Token).ConfigureAwait(true);
		}
	}
}
