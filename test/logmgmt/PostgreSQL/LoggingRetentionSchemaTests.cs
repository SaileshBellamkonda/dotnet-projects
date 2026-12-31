// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>The retention script of the <c>logging</c> schema: legal holds, partition history and the partition lists.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is built from literals of a test.")]
public sealed class LoggingRetentionSchemaTests(LogMgmtPostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	// Months around a fixed time, so that the cases do not depend on the clock.
	private const string CREATE_MONTHS =
		"CREATE TABLE logging.logs_2020_01 PARTITION OF logging.logs FOR VALUES FROM ('2020-01-01T00:00:00+00') TO ('2020-02-01T00:00:00+00');"
		+ "CREATE TABLE logging.logs_2020_02 PARTITION OF logging.logs FOR VALUES FROM ('2020-02-01T00:00:00+00') TO ('2020-03-01T00:00:00+00');"
		+ "CREATE TABLE logging.logs_2020_03 PARTITION OF logging.logs FOR VALUES FROM ('2020-03-01T00:00:00+00') TO ('2020-04-01T00:00:00+00');";

	private ScratchDatabase _database = null!;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		await SchemaScripts.InstallLoggingAsync(_database.DataSource, cancellationToken: Token).ConfigureAwait(true);
		await RunAsync(CREATE_MONTHS).ConfigureAwait(true);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _database.DisposeAsync().ConfigureAwait(true);

	[Fact]
	public async Task Script_AppliedTwice_IsVersion4Async()
	{
		(int _, string path) = SchemaScripts.List("logging").Single(static script => script.Number == 4);

		await RunAsync(await File.ReadAllTextAsync(path, Token).ConfigureAwait(true));

		Assert.Equal(4, await ScalarAsync("SELECT logging.get_version()"));
	}

	[Theory]
	// One kept month keeps the current and the previous one; the bounds are in UTC.
	[InlineData(1, "2020-04-01T00:00:00+00", "logs_2020_01,logs_2020_02")]
	[InlineData(1, "2020-03-31T23:59:59+00", "logs_2020_01")]
	[InlineData(1, "2020-04-01T01:00:00+02", "logs_2020_01")]
	[InlineData(2, "2020-04-01T00:00:00+00", "logs_2020_01")]
	public async Task ExpiredPartitions_FollowUtcMonthsAsync(int keepMonths, string now, string expected)
	{
		object? names = await ScalarAsync(
			$"SET timezone = 'Pacific/Auckland'; SELECT string_agg(n, ',') FROM logging.fn_list_expired_partitions({keepMonths}, '{now}') AS n");

		Assert.Equal(expected, names);
	}

	[Theory]
	[InlineData("0")]
	[InlineData("NULL")]
	public async Task ExpiredPartitions_RefuseLessThanOneMonthAsync(string keepMonths)
	{
		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => RunAsync($"SELECT logging.fn_list_expired_partitions({keepMonths})"));

		Assert.Equal(PostgresErrorCodes.InvalidParameterValue, exception.SqlState);
	}

	[Theory]
	[InlineData("2020-01-15+00", "2020-01-16+00", "logs_2020_01")]
	[InlineData("2020-01-31T23:00:00+00", "2020-02-01T00:00:00+00", "logs_2020_01")]
	[InlineData("2020-01-31T23:00:00+00", "2020-02-01T00:00:01+00", "logs_2020_01,logs_2020_02")]
	[InlineData("2020-02-01+00", "2020-02-02+00", "logs_2020_02")]
	public async Task Hold_CoversTheMonthsItOverlapsAsync(string from, string to, string held)
	{
		// A hold of one application keeps the month, as one of all applications does.
		await RunAsync($"SELECT logging.fn_place_legal_hold('11111111-2222-3333-4444-555555555555', '{from}', '{to}', 'audit', 'alice')");

		Assert.Equal(held, await HeldAsync());
	}

	[Fact]
	public async Task Hold_ReleasedOnce_HoldsNothingAsync()
	{
		object id = (await ScalarAsync("SELECT id FROM logging.fn_place_legal_hold(NULL, '2020-01-01+00', '2020-04-01+00', 'audit', 'alice')"))!;

		Assert.Equal(true, await ScalarAsync($"SELECT logging.fn_release_legal_hold('{id}', 'closed', 'bob')"));
		Assert.Equal(false, await ScalarAsync($"SELECT logging.fn_release_legal_hold('{id}', 'again', 'eve')"));
		Assert.Null(await HeldAsync());
		Assert.Equal("bob closed", await ScalarAsync("SELECT released_by || ' ' || release_reason FROM logging.fn_list_legal_holds(TRUE)"));
		Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM logging.fn_list_legal_holds()"));
	}

	[Fact]
	public async Task Hold_RecordsTheLoginBesideTheNamedActorAsync()
	{
		string role = "holder_" + Guid.NewGuid().ToString("N");
		await RunAsync(
			$"CREATE ROLE {role} LOGIN PASSWORD 'holder'; GRANT USAGE ON SCHEMA logging TO {role};"
			+ $"GRANT EXECUTE ON FUNCTION logging.fn_place_legal_hold(uuid, timestamptz, timestamptz, text, text), logging.fn_release_legal_hold(uuid, text, text) TO {role}");
		NpgsqlConnectionStringBuilder connection = new(fixture.ConnectionString)
		{
			Database = new NpgsqlConnectionStringBuilder(_database.DataSource.ConnectionString).Database,
			Username = role,
			Password = "holder",
		};
		NpgsqlDataSource login = NpgsqlDataSource.Create(connection.ConnectionString);
		await using (login.ConfigureAwait(true))
		{
			await SchemaScripts.RunAsync(
				login,
				"SELECT logging.fn_release_legal_hold(id, 'done', 'bob') FROM logging.fn_place_legal_hold(NULL, '2020-01-01+00', '2020-02-01+00', 'audit', 'alice')",
				Token);
		}

		Assert.Equal(
			$"alice {role} bob {role}",
			await ScalarAsync("SELECT concat_ws(' ', created_by, created_by_login, released_by, released_by_login) FROM logging.legal_holds"));
	}

	[Theory]
	[InlineData("UPDATE logging.legal_holds SET created_by_login = 'other'")]
	[InlineData("DELETE FROM logging.legal_holds")]
	[InlineData("TRUNCATE logging.legal_holds")]
	[InlineData("UPDATE logging.legal_holds SET range_to = '2020-01-02+00'")]
	[InlineData("UPDATE logging.legal_holds SET released_at = now(), released_by = 'b', release_reason = 'r', reason = 'other'")]
	[InlineData("DELETE FROM logging.partition_history")]
	[InlineData("TRUNCATE logging.partition_history")]
	[InlineData("UPDATE logging.partition_history SET action = 'Reattached'")]
	public async Task Records_CannotBeChangedAsync(string statement)
	{
		await RunAsync("SELECT logging.fn_place_legal_hold(NULL, '2020-01-01+00', '2020-02-01+00', 'audit', 'alice')");
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_01', 'Dropped', 'retention')");

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(statement));

		Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
	}

	[Fact]
	public async Task Hold_NamesDroppedAndDetachedMonthsAsync()
	{
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_01', 'Dropped', 'retention')");
		await RunAsync("DROP TABLE logging.logs_2020_01");
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_02");

		object? months = await ScalarAsync(
			"SELECT dropped_months::text || ' ' || detached_months::text FROM logging.fn_place_legal_hold(NULL, '2019-01-01+00', '2021-01-01+00', 'audit', 'alice')");

		Assert.Equal("{2020-01-01} {2020-02-01}", months);
	}

	[Fact]
	public async Task Partitions_ReportStateAsync()
	{
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_02");
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_02', 'DetachStarted', 'retention')");

		object? state = await ScalarAsync(
			"SELECT string_agg(concat_ws(' ', partition_name, is_detached, is_detach_pending, is_indexed, is_removal_open, size_bytes > 0), ';') "
			+ "FROM logging.fn_list_partitions() WHERE partition_name IN ('logs_2020_01', 'logs_2020_02')");

		Assert.Equal("logs_2020_01 f f t f t;logs_2020_02 t f f t t", state);
	}

	[Fact]
	public async Task Partitions_LeaveOutATableWhoseBoundsAreNotItsMonthAsync()
	{
		await RunAsync("CREATE TABLE logging.logs_2019_01 PARTITION OF logging.logs FOR VALUES FROM ('2018-01-01+00') TO ('2018-02-01+00')");

		Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM logging.fn_list_partitions('logs_2019_01')"));
	}

	[Fact]
	public async Task Routines_AreNotExecutableByPublicAsync()
		=> Assert.Equal(0L, await ScalarAsync(
			"SELECT count(*) FROM pg_proc AS p JOIN pg_namespace AS n ON n.oid = p.pronamespace "
			+ "WHERE n.nspname = 'logging' AND p.prosecdef AND has_function_privilege('public', p.oid, 'EXECUTE')"));

	private Task<object?> HeldAsync()
		=> ScalarAsync("SELECT string_agg(partition_name, ',') FROM logging.fn_list_partitions() WHERE is_held");

	private async Task RunAsync(string sql) => await SchemaScripts.RunAsync(_database.DataSource, sql, Token).ConfigureAwait(true);

	private async Task<object?> ScalarAsync(string sql)
	{
		NpgsqlCommand command = _database.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(true))
		{
			object? value = await command.ExecuteScalarAsync(Token).ConfigureAwait(true);

			return value is DBNull ? null : value;
		}
	}
}
