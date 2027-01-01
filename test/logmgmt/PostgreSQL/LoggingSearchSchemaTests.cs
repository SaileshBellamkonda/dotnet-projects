// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// The search script of the <c>logging</c> schema: the query audit table and the two full-text indexes, which the script
/// builds only where that cannot block writers for long. Each test has a database of its own.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a literal of a test.")]
public sealed class LoggingSearchSchemaTests(LogMgmtPostgreSqlContainerFixture fixture) : IAsyncDisposable
{
	private const string INDEXES =
		"ARRAY[to_regclass('logging.idx_logging_logs_message_search'), to_regclass('logging.idx_logging_logs_exception_search')]::oid[]";

	// 0 when the indexes do not exist.
	private const string VALID_PARENTS = $"SELECT count(*) FROM pg_index WHERE indexrelid = ANY({INDEXES}) AND indisvalid";

	private const string LEAF_PARTITIONS = "SELECT count(*) FROM pg_partition_tree('logging.logs') WHERE isleaf";

	// The partitions with both indexes attached to the parents.
	private const string INDEXED_PARTITIONS =
		"SELECT count(*) FROM pg_partition_tree('logging.logs') AS t WHERE t.isleaf AND 2 = ("
		+ "SELECT count(*) FROM pg_index AS i JOIN pg_inherits AS h ON h.inhrelid = i.indexrelid "
		+ $"WHERE i.indrelid = t.relid AND i.indisvalid AND h.inhparent = ANY({INDEXES}))";

	// Over 32 MB of rows in the partition of the current month.
	private const string FILL_LARGE =
		"INSERT INTO logging.logs (application_id, timestamp, level, message) "
		+ "SELECT '11111111-2222-3333-4444-555555555555', now(), 'Information', repeat(md5(g::text), 32) "
		+ "FROM generate_series(1, 40000) AS g";

	// Rows in the current and the previous month only: 28 days back never reaches further, and no older partition exists.
	private const string FILL_SMALL =
		"INSERT INTO logging.logs (application_id, timestamp, level, message, exception) "
		+ "SELECT '11111111-2222-3333-4444-555555555555', now() - make_interval(days => g), 'Error', 'disk full', 'IOException' "
		+ "FROM generate_series(0, 28) AS g";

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
	public async Task Script_EmptyDatabase_IndexesEveryPartitionAsync()
	{
		ScratchDatabase database = await CreateAsync(int.MaxValue);

		Assert.Equal(2L, await ScalarAsync(database, VALID_PARENTS));
		Assert.Equal(await ScalarAsync(database, LEAF_PARTITIONS), await ScalarAsync(database, INDEXED_PARTITIONS));
		Assert.Equal(5, await ScalarAsync(database, "SELECT logging.get_version()"));
	}

	[Fact]
	public async Task Script_SmallTable_BuildsTheIndexesAsync()
	{
		ScratchDatabase database = await CreateAsync(1);
		await SchemaScripts.RunAsync(database.DataSource, FILL_SMALL, Token);

		await ApplySearchScriptAsync(database);
		await ApplySearchScriptAsync(database);

		Assert.Equal(2L, await ScalarAsync(database, VALID_PARENTS));
		Assert.Equal(await ScalarAsync(database, LEAF_PARTITIONS), await ScalarAsync(database, INDEXED_PARTITIONS));
	}

	[Fact]
	public async Task Script_LargeTable_IndexesOnlyEmptyPartitionsAsync()
	{
		ScratchDatabase database = await CreateAsync(1);
		await SchemaScripts.RunAsync(database.DataSource, FILL_LARGE, Token);

		await ApplySearchScriptAsync(database);
		await ApplySearchScriptAsync(database);

		Assert.Equal(0L, await ScalarAsync(database, VALID_PARENTS));
		Assert.Equal(2L, await ScalarAsync(database, $"SELECT count(*) FROM pg_index WHERE indexrelid = ANY({INDEXES})"));
		Assert.Equal((long)(await ScalarAsync(database, LEAF_PARTITIONS))! - 1, await ScalarAsync(database, INDEXED_PARTITIONS));
		Assert.Equal(0L, await ScalarAsync(database,
			"SELECT count(*) FROM pg_index AS i JOIN pg_class AS c ON c.oid = i.indexrelid JOIN pg_am AS a ON a.oid = c.relam "
			+ "WHERE a.amname = 'gin' AND pg_get_indexdef(i.indexrelid) LIKE '%to_tsvector%' AND i.indrelid = "
			+ "(SELECT tableoid FROM logging.logs LIMIT 1)"));
	}

	[Fact]
	public async Task Script_PartitionCreatedAfterwards_HasTheIndexesAsync()
	{
		ScratchDatabase database = await CreateAsync(1);
		await SchemaScripts.RunAsync(database.DataSource, FILL_LARGE, Token);
		await ApplySearchScriptAsync(database);
		long indexed = (long)(await ScalarAsync(database, INDEXED_PARTITIONS))!;

		await SchemaScripts.RunAsync(database.DataSource, "CALL logging.sp_ensure_partitions(1, 5)", Token);

		Assert.Equal(indexed + 2, await ScalarAsync(database, INDEXED_PARTITIONS));
	}

	[Fact]
	public async Task Script_TableBeingWritten_GivesUpAfterTheLockTimeoutAsync()
	{
		ScratchDatabase database = await CreateAsync(1);
		NpgsqlConnection writer = await database.DataSource.OpenConnectionAsync(Token).ConfigureAwait(true);
		await using (writer.ConfigureAwait(true))
		{
			// The open transaction holds its lock on the table until the connection closes.
			NpgsqlCommand insert = new("BEGIN; " + FILL_SMALL, writer);
			await using (insert.ConfigureAwait(true))
			{
				await insert.ExecuteNonQueryAsync(Token).ConfigureAwait(true);
			}

			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => ApplySearchScriptAsync(database));

			Assert.Equal("55P03", exception.SqlState);
		}
	}

	[Theory]
	[InlineData("UPDATE logging.query_audit SET row_count = 2")]
	[InlineData("DELETE FROM logging.query_audit")]
	[InlineData("TRUNCATE logging.query_audit")]
	public async Task QueryAudit_ChangeOrRemoval_IsRefusedAsync(string statement)
	{
		ScratchDatabase database = await CreateAsync(int.MaxValue);
		await SchemaScripts.RunAsync(database.DataSource, "INSERT INTO logging.query_audit (actor, filter, row_count) VALUES ('a', '{}', 1)", Token);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => SchemaScripts.RunAsync(database.DataSource, statement, Token));

		Assert.Equal("42501", exception.SqlState);
	}

	// A tsvector holds under 1 MB. Words of one and of several bytes per character, plain and joined, so that the parser
	// also stores the compounds: without the length bound of the indexed expression each of these fails.
	[Theory]
	[InlineData('a', ' ')]
	[InlineData('a', '-')]
	[InlineData('a', '/')]
	[InlineData(0x4E00, ' ')]
	[InlineData(0x20000, ' ')]
	[InlineData(0x20000, '-')]
	public async Task LongText_IndexBuildInsertAndCopy_SucceedAsync(int firstLetter, char separator)
	{
		string text = DistinctWords(2 * 1024 * 1024, firstLetter, separator);
		LogEntry entry = new()
		{
			ApplicationId = Guid.Parse("11111111-2222-3333-4444-555555555555"),
			Timestamp = DateTimeOffset.UtcNow,
			Level = "Error",
			Message = text,
			Exception = text,
		};
		ScratchDatabase database = await CreateAsync(1);
		LogRepository repository = new(database.DataSource, NullLogger<LogRepository>.Instance);
		await repository.WriteAsync(entry, Token).ConfigureAwait(true);

		await ApplySearchScriptAsync(database);
		await repository.WriteAsync(entry, Token).ConfigureAwait(true);
		await repository.WriteAsync([entry, entry], Token).ConfigureAwait(true);

		Assert.Equal(2L, await ScalarAsync(database, VALID_PARENTS));
		Assert.Equal(4L, await ScalarAsync(database, "SELECT count(*) FROM logging.logs"));
	}

	private static string DistinctWords(int bytes, int firstLetter, char separator)
	{
		const int letters = 26;
		StringBuilder text = new();
		int size = 0;
		for (int word = 0; size < bytes; word++)
		{
			for (int rest = word, position = 0; position < 4; position++, rest /= letters)
			{
				string letter = char.ConvertFromUtf32(firstLetter + (rest % letters));
				text.Append(letter);
				size += Encoding.UTF8.GetByteCount(letter);
			}

			// Joined words come in groups of three, each group a word of its own.
			text.Append(word % 3 == 2 ? ' ' : separator);
			size++;
		}

		return text.ToString();
	}

	private async Task<ScratchDatabase> CreateAsync(int loggingVersion)
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		_databases.Add(database);
		await SchemaScripts.InstallLoggingAsync(database.DataSource, loggingVersion, Token).ConfigureAwait(true);

		// The data source was made before the scripts added hstore.
		NpgsqlConnection connection = await database.DataSource.OpenConnectionAsync(Token).ConfigureAwait(true);
		await using (connection.ConfigureAwait(true))
		{
			await connection.ReloadTypesAsync(Token).ConfigureAwait(true);
		}

		return database;
	}

	private static async Task ApplySearchScriptAsync(ScratchDatabase database)
	{
		(int Number, string Path) script = SchemaScripts.List("logging").FirstOrDefault(static script => script.Number == 2);
		if (script.Path is not null)
		{
			await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(script.Path, Token).ConfigureAwait(true), Token).ConfigureAwait(true);
		}
	}

	private static async Task<object?> ScalarAsync(ScratchDatabase database, string sql)
	{
		NpgsqlCommand command = database.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(true))
		{
			return await command.ExecuteScalarAsync(Token).ConfigureAwait(true);
		}
	}
}
