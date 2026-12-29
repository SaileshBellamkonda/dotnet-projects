// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Steps.Data.Internal;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// The <c>Database/Transaction</c> step against PostgreSQL: all statements commit or none does, a guard statement that changes no row leaves out the rest, and the
/// isolation level reaches the server. Every expectation is read back over a connection of its own, so it sees committed data only.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The SQL of these tests is built from their own constants and table names.")]
public sealed class DatabaseStepsTransactionTests(PostgreSqlServerFixture server) : IClassFixture<PostgreSqlServerFixture>
{
	// Each test has its own table, so that tests do not see each other's rows.
	private readonly string _table = $"t_{Guid.NewGuid():N}";

	static DatabaseStepsTransactionTests()
		=> DbProviderFactories.RegisterFactory("Npgsql", NpgsqlFactory.Instance);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Transaction_WithStatementsThatSucceed_CommitsThemAndCountsTheRows()
	{
		await CreateTableAsync().ConfigureAwait(true);

		StepResponse<DatabaseTransactionResultV1> response = await CreateSteps().ExecuteTransactionV1Async(
			[Insert("a", "b"), new($"UPDATE {_table} SET v = v || '!'"), new($"DELETE FROM {_table} WHERE v = 'none'")],
			cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(StepCode.Success, response.Code);
		Assert.Equal([2, 2, 0], response.Data!.RowsAffected);
		Assert.False(response.Data.Skipped);
		Assert.Equal(["a!", "b!"], await ReadAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task Transaction_WhenAStatementFails_RollsBackEveryStatement()
	{
		await CreateTableAsync().ConfigureAwait(true);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps().ExecuteTransactionV1Async(
			[Insert("a"), Insert("a"), Insert("c")], cancellationToken: Token)).ConfigureAwait(true);

		Assert.StartsWith("Statement 2 of 3 failed and the transaction was rolled back: 23505:", thrown.Message, StringComparison.Ordinal);
		Assert.IsType<PostgresException>(thrown.InnerException);
		Assert.Empty(await ReadAsync().ConfigureAwait(true));
	}

	// A deferred constraint is checked at the commit, so this is a failure of the commit itself.
	[Fact]
	public async Task Transaction_WhenTheCommitFails_FailsAndKeepsNothing()
	{
		await ExecuteAsync($"CREATE TABLE {_table} (v text NOT NULL UNIQUE DEFERRABLE INITIALLY DEFERRED)").ConfigureAwait(true);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps().ExecuteTransactionV1Async(
			[Insert("a"), Insert("a")], cancellationToken: Token)).ConfigureAwait(true);

		Assert.StartsWith("The transaction could not be committed: 23505:", thrown.Message, StringComparison.Ordinal);
		Assert.Empty(await ReadAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task Transaction_WhenCanceledDuringAStatement_ThrowsOperationCanceledAndKeepsNothing()
	{
		await CreateTableAsync().ConfigureAwait(true);
		using CancellationTokenSource canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
		DatabaseSteps steps = CreateSteps(options => options.ConfigureDbCommand = command =>
		{
			if (command.CommandText.Contains("pg_sleep", StringComparison.Ordinal))
			{
				canceled.CancelAfter(TimeSpan.FromMilliseconds(500));
			}
		});

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => steps.ExecuteTransactionV1Async(
			[Insert("a"), new("SELECT pg_sleep(60)")], cancellationToken: canceled.Token)).ConfigureAwait(true);

		Assert.IsNotType<StepFailureException>(thrown);
		Assert.Empty(await ReadAsync().ConfigureAwait(true));
	}

	// The pattern the guide recommends for retries: an insert of a business key that does nothing the second time.
	[Fact]
	public async Task Transaction_RunTwiceWithAGuardFirst_HasItsEffectOnce()
	{
		await CreateTableAsync().ConfigureAwait(true);
		await ExecuteAsync($"CREATE TABLE {_table}_log (v text NOT NULL)").ConfigureAwait(true);
		DatabaseStatementV1[] statements = [Guard("key-1"), new($"INSERT INTO {_table}_log (v) VALUES ('effect')")];
		DatabaseSteps steps = CreateSteps();

		StepResponse<DatabaseTransactionResultV1> first = await steps.ExecuteTransactionV1Async(statements, cancellationToken: Token).ConfigureAwait(true);
		StepResponse<DatabaseTransactionResultV1> second = await steps.ExecuteTransactionV1Async(statements, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal([1, 1], first.Data!.RowsAffected);
		Assert.False(first.Data.Skipped);
		Assert.Equal([0], second.Data!.RowsAffected);
		Assert.True(second.Data.Skipped);
		Assert.Equal(["effect"], await ReadAsync($"{_table}_log").ConfigureAwait(true));
	}

	// "Skip the rest": what ran before the guard is committed, what comes after it does not run.
	[Fact]
	public async Task Transaction_WhenAGuardInTheMiddleChangesNoRow_CommitsWhatRanAndSkipsTheRest()
	{
		await CreateTableAsync().ConfigureAwait(true);
		await ExecuteAsync($"INSERT INTO {_table} (v) VALUES ('key-1')").ConfigureAwait(true);

		StepResponse<DatabaseTransactionResultV1> response = await CreateSteps().ExecuteTransactionV1Async(
			[Insert("before"), Guard("key-1"), Insert("after")], cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal([1, 0], response.Data!.RowsAffected);
		Assert.True(response.Data.Skipped);
		Assert.Equal(["before", "key-1"], await ReadAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task Transaction_WhenAStatementWithoutTheMarkChangesNoRow_RunsTheRest()
	{
		await CreateTableAsync().ConfigureAwait(true);

		StepResponse<DatabaseTransactionResultV1> response = await CreateSteps().ExecuteTransactionV1Async(
			[new($"DELETE FROM {_table}"), Insert("a")], cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal([0, 1], response.Data!.RowsAffected);
		Assert.False(response.Data.Skipped);
		Assert.Equal(["a"], await ReadAsync().ConfigureAwait(true));
	}

	// Npgsql reports -1 for a SELECT: such a guard could never fire and a retry would repeat the effects, so it is refused.
	[Fact]
	public async Task Transaction_WhenAGuardReportsNoNumberOfRows_FailsAndRollsBack()
	{
		await CreateTableAsync().ConfigureAwait(true);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps().ExecuteTransactionV1Async(
			[Insert("a"), new($"SELECT v FROM {_table} WHERE false", SkipRestIfNoRows: true)], cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal(
			"Statement 2 of 2 failed and the transaction was rolled back: SkipRestIfNoRows needs a statement that reports the number of rows it changed.",
			thrown.Message);
		Assert.Empty(await ReadAsync().ConfigureAwait(true));
	}

	[Theory]
	[InlineData(null, "read committed")]
	[InlineData(IsolationLevel.ReadCommitted, "read committed")]
	[InlineData(IsolationLevel.RepeatableRead, "repeatable read")]
	[InlineData(IsolationLevel.Serializable, "serializable")]
	public async Task Transaction_WithAnIsolationLevel_RunsAtThatLevel(IsolationLevel? isolation, string expected)
	{
		await CreateTableAsync().ConfigureAwait(true);

		await CreateSteps().ExecuteTransactionV1Async(
			[new($"INSERT INTO {_table} (v) SELECT current_setting('transaction_isolation')")], isolation, Token).ConfigureAwait(true);

		Assert.Equal([expected], await ReadAsync().ConfigureAwait(true));
	}

	// PostgreSQL has no Chaos level, and Npgsql refuses it when the transaction starts.
	[Fact]
	public async Task Transaction_WithAnIsolationLevelTheDatabaseHasNot_FailsBeforeAnyStatement()
	{
		await CreateTableAsync().ConfigureAwait(true);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps().ExecuteTransactionV1Async(
			[Insert("a")], IsolationLevel.Chaos, Token)).ConfigureAwait(true);

		Assert.StartsWith("The transaction could not be started: ", thrown.Message, StringComparison.Ordinal);
		Assert.Empty(await ReadAsync().ConfigureAwait(true));
	}

	// A dispatched step gets its input back from JSON, so each parameter value arrives as a JsonElement.
	[Fact]
	public async Task Transaction_WithTheInputOfADispatchedStep_BindsEveryValueAsAParameter()
	{
		await ExecuteAsync($"CREATE TABLE {_table} (v text NOT NULL, n bigint NOT NULL, note text)").ConfigureAwait(true);
		const string HOSTILE = "x'); DROP TABLE t; --";
		DatabaseStatementV1[] statements =
		[
			new($"INSERT INTO {_table} (v, n, note) VALUES (@Value, @Number, @Note)",
				new() { ["Value"] = HOSTILE, ["Number"] = 7, ["Note"] = null }, SkipRestIfNoRows: true),
		];
		DatabaseStatementV1[] dispatched = JsonSerializer.Deserialize<DatabaseStatementV1[]>(JsonSerializer.Serialize(statements))!;

		StepResponse<DatabaseTransactionResultV1> response = await CreateSteps().ExecuteTransactionV1Async(dispatched, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal([1], response.Data!.RowsAffected);
		Assert.Equal([HOSTILE], await ReadAsync().ConfigureAwait(true));
	}

	// The server answers a wrong password with SQL state 28P01.
	[Fact]
	public async Task Transaction_WithAWrongPassword_FailsWithoutThePassword()
	{
		const string PASSWORD = "wrong-password-7f3a";
		string connectionString = new NpgsqlConnectionStringBuilder(server.RequireConnectionString()) { Password = PASSWORD }.ConnectionString;
		RecordingLogger logger = new();
		DatabaseSteps steps = CreateSteps(options => options.ConnectionString = connectionString, logger);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.ExecuteTransactionV1Async([new("SELECT 1")], cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("The database connection could not be opened (PostgresException, SQLSTATE 28P01).", thrown.Message);
		Assert.Null(thrown.InnerException);
		Assert.DoesNotContain(PASSWORD, thrown.ToString(), StringComparison.Ordinal);
		string entry = Assert.Single(logger.Entries);
		Assert.DoesNotContain(PASSWORD, entry, StringComparison.Ordinal);
	}

	private DatabaseStatementV1 Insert(params string[] values)
		=> new($"INSERT INTO {_table} (v) SELECT unnest(@Values)", new() { ["Values"] = values });

	private DatabaseStatementV1 Guard(string key)
		=> new($"INSERT INTO {_table} (v) VALUES (@Key) ON CONFLICT DO NOTHING", new() { ["Key"] = key }, SkipRestIfNoRows: true);

	private DatabaseSteps CreateSteps(Action<DatabaseOptions>? configure = null, RecordingLogger? logger = null)
	{
		DatabaseOptions options = new() { ProviderName = "Npgsql", ConnectionString = server.RequireConnectionString() };
		configure?.Invoke(options);
		return new DatabaseSteps(options, logger ?? new RecordingLogger(), meterFactory: null);
	}

	private Task CreateTableAsync() => ExecuteAsync($"CREATE TABLE {_table} (v text NOT NULL PRIMARY KEY)");

	private async Task ExecuteAsync(string sql)
	{
		using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(server.RequireConnectionString());
		using NpgsqlCommand command = dataSource.CreateCommand(sql);
		_ = await command.ExecuteNonQueryAsync(Token).ConfigureAwait(false);
	}

	private async Task<IReadOnlyList<string>> ReadAsync(string? table = null)
	{
		using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(server.RequireConnectionString());
		using NpgsqlCommand command = dataSource.CreateCommand($"SELECT v FROM {table ?? _table} ORDER BY v");
		using NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token).ConfigureAwait(false);
		List<string> values = [];
		while (await reader.ReadAsync(Token).ConfigureAwait(false))
		{
			values.Add(reader.GetString(0));
		}

		return values;
	}
}
