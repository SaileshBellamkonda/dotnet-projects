// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.LogMgmt;

/// <summary>The retention service against a database of the test's own, at a fixed time.</summary>
/// <remarks>At 15 April 2020 with one kept month, January and February 2020 are expired and March is kept.</remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is built from literals of a test.")]
public sealed class LogRetentionServiceTests(LogMgmtPostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const string STATE =
		"SELECT COALESCE(string_agg(partition_name || CASE WHEN is_detach_pending THEN ':pending' WHEN is_detached THEN ':detached' ELSE '' END, ','), '') "
		+ "FROM logging.fn_list_partitions() WHERE partition_name < 'logs_2021'";

	private const string HISTORY =
		"SELECT COALESCE(string_agg(partition_name || ' ' || action || ' ' || created_by, ', ' ORDER BY id), '') FROM logging.fn_list_partition_history()";

	private const string ALL_MONTHS = "logs_2020_01,logs_2020_02,logs_2020_03";

	private static readonly DateTimeOffset _now = new(2020, 4, 15, 12, 0, 0, TimeSpan.Zero);

	private ScratchDatabase _database = null!;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		await SchemaScripts.InstallLoggingAsync(_database.DataSource, cancellationToken: Token).ConfigureAwait(true);
		await RunAsync(
			"CREATE TABLE logging.logs_2020_01 PARTITION OF logging.logs FOR VALUES FROM ('2020-01-01+00') TO ('2020-02-01+00');"
			+ "CREATE TABLE logging.logs_2020_02 PARTITION OF logging.logs FOR VALUES FROM ('2020-02-01+00') TO ('2020-03-01+00');"
			+ "CREATE TABLE logging.logs_2020_03 PARTITION OF logging.logs FOR VALUES FROM ('2020-03-01+00') TO ('2020-04-01+00');"
			+ "INSERT INTO logging.logs (application_id, timestamp, level, message) "
			+ "VALUES ('11111111-2222-3333-4444-555555555555', '2020-01-15+00', 'Information', 'kept or dropped')").ConfigureAwait(true);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _database.DisposeAsync().ConfigureAwait(true);

	[Fact]
	public async Task Run_DryRun_ReportsAndChangesNothingAsync()
	{
		using LogRetentionService service = Service(static options => options.DryRun = true);

		LogRetentionRunResult result = await service.RunOnceAsync(Token);

		Assert.Equal(["logs_2020_01", "logs_2020_02"], result.Dropped);
		Assert.Equal(ALL_MONTHS, await StateAsync());
		Assert.Equal("", await HistoryAsync());
	}

	[Fact]
	public async Task Run_DropsExpiredMonthsAndKeepsHeldOnesAsync()
	{
		await HoldAsync("2020-02-10+00", "2020-02-11+00");
		using LogRetentionService service = Service();

		LogRetentionRunResult result = await service.RunOnceAsync(Token);
		LogRetentionRunResult again = await service.RunOnceAsync(Token);

		Assert.Equal(["logs_2020_01"], result.Dropped);
		Assert.Equal(["logs_2020_02"], result.Held);
		Assert.Empty(again.Dropped);
		Assert.Equal("logs_2020_02,logs_2020_03", await StateAsync());
		Assert.Equal("logs_2020_01 DetachStarted retention, logs_2020_01 Dropped retention", await HistoryAsync());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Run_AfterAStopBetweenDetachAndDrop_FinishesUnlessHeldAsync(bool held)
	{
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_01', 'DetachStarted', 'retention')");
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_01 CONCURRENTLY");

		await AssertFinishedAsync(held);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Run_AfterACancelledDetach_FinalizesAndFinishesUnlessHeldAsync(bool held)
	{
		NpgsqlConnection reader = await OpenReadingTransactionAsync();
		await using (reader.ConfigureAwait(true))
		{
			using LogRetentionService stopped = Service(static options => options.LockTimeout = TimeSpan.FromMilliseconds(200));

			await Assert.ThrowsAsync<InvalidOperationException>(() => stopped.RunOnceAsync(Token));
			Assert.Contains("logs_2020_01:pending", await StateAsync(), StringComparison.Ordinal);
		}

		await AssertFinishedAsync(held);
	}

	[Fact]
	public async Task Run_HoldPlacedWhileAMonthIsRemoved_WaitsAsync()
	{
		NpgsqlConnection reader = await OpenReadingTransactionAsync();
		await using (reader.ConfigureAwait(true))
		{
			using LogRetentionService service = Service(static options => options.LockTimeout = TimeSpan.FromSeconds(20));
			Task<LogRetentionRunResult> run = service.RunOnceAsync(Token);
			while (await ScalarAsync("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE '%DETACH%' AND datname = current_database() AND pid <> pg_backend_pid()") is 0L)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(50), Token);
			}

			await Assert.ThrowsAsync<TimeoutException>(() => new LogRetentionStore(_database.DataSource, TimeSpan.FromMilliseconds(200))
				.PlaceHoldAsync(null, _now.AddMonths(-3), _now.AddMonths(-2), "late", "alice", Token));

			await ExecuteAsync(reader, "COMMIT");
			Assert.Equal(["logs_2020_01", "logs_2020_02"], (await run.ConfigureAwait(true)).Dropped);
		}
	}

	[Fact]
	public async Task Run_WhenReattachingFails_KeepsTheTableAndFailsAsync()
	{
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_01");
		await RunAsync("CREATE TABLE logging.january PARTITION OF logging.logs FOR VALUES FROM ('2020-01-01+00') TO ('2020-02-01+00')");
		await HoldAsync("2020-01-01+00", "2020-02-01+00");
		using LogRetentionService service = Service();

		await Assert.ThrowsAsync<InvalidOperationException>(() => service.RunOnceAsync(Token));

		Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM logging.logs_2020_01"));
		Assert.DoesNotContain("logs_2020_01", await HistoryAsync(), StringComparison.Ordinal);
		// The other months are still handled.
		Assert.Contains("logs_2020_02 Dropped", await HistoryAsync(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Run_MonthDetachedByAnOperator_IsLeftAloneAsync()
	{
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_01");
		using LogRetentionService service = Service();

		await service.RunOnceAsync(Token);

		Assert.Equal("logs_2020_01:detached,logs_2020_03", await StateAsync());
	}

	[Fact]
	public async Task Run_AfterADetachThatFailed_NeverDropsAMonthDetachedByAnOperatorAsync()
	{
		NpgsqlConnection blocker = await _database.DataSource.OpenConnectionAsync(Token);
		await using (blocker.ConfigureAwait(true))
		{
			// The detach cannot take its lock, so it leaves the month attached.
			await ExecuteAsync(blocker, "BEGIN; LOCK TABLE ONLY logging.logs IN SHARE UPDATE EXCLUSIVE MODE");
			using LogRetentionService failing = Service(static options => options.LockTimeout = TimeSpan.FromMilliseconds(200));

			await Assert.ThrowsAsync<InvalidOperationException>(() => failing.RunOnceAsync(Token));
		}

		Assert.Contains("logs_2020_01 DetachAbandoned", await HistoryAsync(), StringComparison.Ordinal);
		await AssertAManualDetachIsKeptAsync();
	}

	[Fact]
	public async Task Run_AfterAStopBeforeTheDetach_ClosesTheRemovalAsync()
	{
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_01', 'DetachStarted', 'retention')");
		using LogRetentionService keeping = Service(static options => options.KeepMonths = 6);

		await keeping.RunOnceAsync(Token);

		Assert.Contains("logs_2020_01 DetachAbandoned", await HistoryAsync(), StringComparison.Ordinal);
		await AssertAManualDetachIsKeptAsync();
	}

	[Fact]
	public async Task Run_StoppedRemovalOfAMonthThatIsKeptAgain_AttachesItAsync()
	{
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_01', 'DetachStarted', 'retention')");
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_01 CONCURRENTLY");
		using LogRetentionService service = Service(static options => options.KeepMonths = 6);

		LogRetentionRunResult result = await service.RunOnceAsync(Token);

		Assert.Equal(["logs_2020_01"], result.Reattached);
		Assert.Equal(ALL_MONTHS, await StateAsync());
	}

	[Fact]
	public async Task Run_WhileAnotherHostRuns_DoesNothingAsync()
	{
		NpgsqlConnection other = await _database.DataSource.OpenConnectionAsync(Token);
		await using (other.ConfigureAwait(true))
		{
			await ExecuteAsync(other, "SELECT pg_advisory_lock(1819240307, 3)");
			using LogRetentionService service = Service();

			LogRetentionRunResult result = await service.RunOnceAsync(Token);

			Assert.True(result.Skipped);
			Assert.Equal(ALL_MONTHS, await StateAsync());
		}
	}

	[Fact]
	public async Task Run_WithALoginThatIsAMemberOfTheOwner_DropsAsync()
	{
		string role = "retention_" + Guid.NewGuid().ToString("N");
		await RunAsync($"CREATE ROLE {role} LOGIN PASSWORD 'retention' IN ROLE goldbull_owner");
		NpgsqlDataSource login = NpgsqlDataSource.Create(
			new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = DatabaseName(), Username = role, Password = "retention" }.ConnectionString);
		await using (login.ConfigureAwait(true))
		{
			using LogRetentionService service = Service(dataSource: login);

			Assert.Equal(["logs_2020_01", "logs_2020_02"], (await service.RunOnceAsync(Token)).Dropped);
		}
	}

	[Theory]
	[InlineData(true, "logs_2020_03")]
	[InlineData(false, ALL_MONTHS)]
	public async Task Host_RunsTheServiceOnlyWhenEnabledAsync(bool enabled, string left)
	{
		using SchemaCheckHost host = new(_database.DataSource, services =>
		{
			services.AddSingleton<TimeProvider>(new FixedTime(_now));
			services.AddKeyedSingleton("retention", _database.DataSource);
			services.AddLogManagementPostgreSqlRetentionService("retention", options =>
			{
				options.Enabled = enabled;
				options.KeepMonths = 1;
			});
		});

		await host.StartAsync(Token);
		for (int attempt = 0; attempt < 100 && await StateAsync() != "logs_2020_03"; attempt++)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(enabled ? 100 : 5), Token);
		}

		Assert.Equal(left, await StateAsync());
	}

	[Theory]
	[InlineData(0, 1000, 5)]
	[InlineData(1, 0, 5)]
	[InlineData(1, 1000, 0)]
	public void Registration_WithAnImpossibleOption_IsRefused(int keepMonths, int intervalSeconds, int lockTimeoutSeconds)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => new ServiceCollection().AddLogManagementPostgreSqlRetentionService("retention", options =>
		{
			options.KeepMonths = keepMonths;
			options.Interval = TimeSpan.FromSeconds(intervalSeconds);
			options.LockTimeout = TimeSpan.FromSeconds(lockTimeoutSeconds);
		}));

	private async Task AssertAManualDetachIsKeptAsync()
	{
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_01").ConfigureAwait(true);
		using LogRetentionService service = Service();

		await service.RunOnceAsync(Token).ConfigureAwait(true);

		Assert.Contains("logs_2020_01:detached", await StateAsync().ConfigureAwait(true), StringComparison.Ordinal);
	}

	private async Task AssertFinishedAsync(bool held)
	{
		if (held)
		{
			await HoldAsync("2020-01-01+00", "2020-02-01+00").ConfigureAwait(true);
		}

		using LogRetentionService service = Service();
		LogRetentionRunResult result = await service.RunOnceAsync(Token).ConfigureAwait(true);

		if (held)
		{
			Assert.Equal(["logs_2020_01"], result.Reattached);
			Assert.Equal("logs_2020_01,logs_2020_03", await StateAsync().ConfigureAwait(true));
			Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM logging.logs").ConfigureAwait(true));
			// The append-only trigger is back with the partition.
			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => RunAsync("DELETE FROM logging.logs_2020_01")).ConfigureAwait(true);
			Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
			Assert.Contains("logs_2020_01 Reattached", await HistoryAsync().ConfigureAwait(true), StringComparison.Ordinal);
		}
		else
		{
			Assert.Contains("logs_2020_01", result.Dropped);
			Assert.Equal("logs_2020_03", await StateAsync().ConfigureAwait(true));
			Assert.Contains("logs_2020_01 Dropped", await HistoryAsync().ConfigureAwait(true), StringComparison.Ordinal);
		}
	}

	private LogRetentionService Service(Action<LogRetentionOptions>? configure = null, NpgsqlDataSource? dataSource = null)
	{
		LogRetentionOptions options = new() { Enabled = true, KeepMonths = 1 };
		configure?.Invoke(options);

		return new LogRetentionService(dataSource ?? _database.DataSource, options, new FixedTime(_now), NullLogger<LogRetentionService>.Instance);
	}

	private string DatabaseName() => new NpgsqlConnectionStringBuilder(_database.DataSource.ConnectionString).Database!;

	private async Task<NpgsqlConnection> OpenReadingTransactionAsync()
	{
		NpgsqlConnection connection = await _database.DataSource.OpenConnectionAsync(Token).ConfigureAwait(true);
		await ExecuteAsync(connection, "BEGIN; SELECT count(*) FROM logging.logs").ConfigureAwait(true);

		return connection;
	}

	private Task HoldAsync(string from, string to)
		=> RunAsync($"SELECT logging.fn_place_legal_hold(NULL, '{from}', '{to}', 'case', 'alice')");

	private async Task<string> StateAsync() => (string)(await ScalarAsync(STATE).ConfigureAwait(true))!;

	private async Task<string> HistoryAsync() => (string)(await ScalarAsync(HISTORY).ConfigureAwait(true))!;

	private async Task RunAsync(string sql) => await SchemaScripts.RunAsync(_database.DataSource, sql, Token).ConfigureAwait(true);

	private async Task<object?> ScalarAsync(string sql)
	{
		NpgsqlCommand command = _database.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(true))
		{
			return await command.ExecuteScalarAsync(Token).ConfigureAwait(true);
		}
	}

	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(true))
		{
			_ = await command.ExecuteNonQueryAsync(Token).ConfigureAwait(true);
		}
	}

	private sealed class FixedTime(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}
}
