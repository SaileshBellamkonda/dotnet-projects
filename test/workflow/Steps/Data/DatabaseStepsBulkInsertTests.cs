// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Data.Internal;

using NpgsqlTypes;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// The <c>Database/BulkInsert</c> step against PostgreSQL, a provider with <see cref="DbBatch"/>: all rows are inserted or none is, and no failure holds a row
/// value. The server is asked to report error details, so that its text holds values. Every expectation is read back over a connection of its own.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The SQL of these tests is built from their own constants and table names.")]
public sealed class DatabaseStepsBulkInsertTests : IClassFixture<PostgreSqlServerFixture>, IDisposable
{
	// Each test has its own table, so that tests do not see each other's rows.
	private readonly string _table = $"b_{Guid.NewGuid():N}";
	private readonly PostgreSqlServerFixture _server;
	private readonly WrappingProviderFactory _factory = new(NpgsqlFactory.Instance);
	private readonly RecordingLogger _logger = new();

	public DatabaseStepsBulkInsertTests(PostgreSqlServerFixture server) => _server = server;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _factory.Dispose();

	[Theory]
	[InlineData(1, 5)]
	[InlineData(2, 3)]
	[InlineData(5, 1)]
	[InlineData(int.MaxValue, 1)]
	public async Task BulkInsert_WithRows_InsertsThemInBatches(int batchSize, int batches)
	{
		await CreateTableAsync().ConfigureAwait(true);

		StepResponse<DatabaseBulkInsertResultV1> response = await CreateSteps().ExecuteBulkInsertV1Async(
			_table, ["v"], Keys("a", "b", "c", "d", "e"), batchSize, Token).ConfigureAwait(true);

		Assert.Equal(StepCode.Success, response.Code);
		Assert.Equal(5, response.Data!.RowsInserted);
		Assert.Equal(batches, _factory.Batches);
		Assert.Equal(["a", "b", "c", "d", "e"], await ReadAsync($"SELECT v FROM {_table} ORDER BY v").ConfigureAwait(true));
	}

	// Quoted names are matched as they are written, also reserved words and capitals.
	[Fact]
	public async Task BulkInsert_IntoATableOfASchema_QuotesEveryName()
	{
		await ExecuteAsync($"""CREATE SCHEMA "S_{_table}" CREATE TABLE "User" ("Order" text, "select" bigint, x double precision, f boolean)""").ConfigureAwait(true);
		const string HOSTILE = "x'); DROP TABLE t; --";

		await CreateSteps().ExecuteBulkInsertV1Async(
			$"S_{_table}.User", ["Order", "select", "x", "f"], [new JsonArray(HOSTILE, 7, 1.5, true), new JsonArray(null, null, null, null)],
			cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(
			[$"{HOSTILE}|7|1.5|true", "null|null|null|null"],
			await ReadAsync($"""SELECT concat_ws('|', coalesce("Order", 'null'), coalesce("select"::text, 'null'), coalesce(x::text, 'null'), coalesce(f::text, 'null')) FROM "S_{_table}"."User" ORDER BY "Order" NULLS LAST""").ConfigureAwait(true));
	}

	// A dispatched step gets its input back from JSON.
	[Fact]
	public async Task BulkInsert_WithTheInputOfADispatchedStep_InsertsTheRows()
	{
		await ExecuteAsync($"CREATE TABLE {_table} (v text, n bigint, tags text[])").ConfigureAwait(true);
		JsonArray rows = JsonSerializer.Deserialize<JsonArray>(JsonSerializer.Serialize(new JsonArray(new JsonArray("a", 7, new JsonArray("x", "y")))))!;

		await CreateSteps().ExecuteBulkInsertV1Async(_table, ["v", "n", "tags"], rows, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(["a|7|x,y"], await ReadAsync($"SELECT v || '|' || n || '|' || array_to_string(tags, ',') FROM {_table}").ConfigureAwait(true));
	}

	// The hook for commands cannot reach a batch, so a host that sets it gets one command for each row.
	[Fact]
	public async Task BulkInsert_WithACommandHook_RunsOneCommandForEachRow()
	{
		await CreateTableAsync().ConfigureAwait(true);
		int commands = 0;

		await CreateSteps(options => options.ConfigureDbCommand = _ => commands++)
			.ExecuteBulkInsertV1Async(_table, ["v"], Keys("a", "b"), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(2, commands);
		Assert.Equal(0, _factory.Batches);
		Assert.Equal(["a", "b"], await ReadAsync($"SELECT v FROM {_table} ORDER BY v").ConfigureAwait(true));
	}

	// Text is bound as text. A host that wants the server to read it as the type of the column says so with the parameter hook, which changes text only.
	[Theory]
	[InlineData("uuid", "11111111-2222-3333-4444-555555555555", "11111111-2222-3333-4444-555555555555")]
	[InlineData("timestamptz", "2026-01-02T03:04:05Z", "2026-01-02 03:04:05+00")]
	[InlineData("jsonb", "{\"a\": [1]}", "{\"a\": [1]}")]
	public async Task BulkInsert_OfTextIntoAnotherColumnType_NeedsTheParameterHook(string type, string value, string stored)
	{
		await ExecuteAsync($"CREATE TABLE {_table} (v {type}, n bigint, f boolean)").ConfigureAwait(true);
		JsonArray rows = [new JsonArray(value, 7, true), new JsonArray(null, null, null)];

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => CreateSteps().ExecuteBulkInsertV1Async(_table, ["v", "n", "f"], rows, cancellationToken: Token)).ConfigureAwait(true);
		await CreateSteps(TextTypedByTheServer).ExecuteBulkInsertV1Async(_table, ["v", "n", "f"], rows, cancellationToken: Token).ConfigureAwait(true);

		Assert.Contains("SQLSTATE 42804", thrown.Message, StringComparison.Ordinal);
		Assert.Equal(
			[$"{stored}|7|true", "null|null|null"],
			await ReadAsync($"SELECT concat_ws('|', coalesce(v::text, 'null'), coalesce(n::text, 'null'), coalesce(f::text, 'null')) FROM {_table} ORDER BY n NULLS LAST")
				.ConfigureAwait(true));
	}

	// The same hook serves the other steps, and without it a cast in the SQL does for one parameter.
	[Fact]
	public async Task Steps_WithATextParameterForAUuidColumn_TakeTheParameterHookOrACast()
	{
		const string ID = "11111111-2222-3333-4444-555555555555";
		await ExecuteAsync($"CREATE TABLE {_table} (id uuid)").ConfigureAwait(true);
		Dictionary<string, object?> parameters = new() { ["Id"] = ID };
		DatabaseSteps hooked = CreateSteps(TextTypedByTheServer);

		await CreateSteps().ExecuteNonQueryV2Async($"INSERT INTO {_table} VALUES (@Id::uuid)", parameters, cancellationToken: Token).ConfigureAwait(true);
		await hooked.ExecuteNonQueryV2Async($"INSERT INTO {_table} VALUES (@Id)", parameters, cancellationToken: Token).ConfigureAwait(true);
		StepResponse<JsonNode> count = await hooked.ExecuteScalarV2Async(
			$"SELECT count(*) FROM {_table} WHERE id = @Id", parameters, cancellationToken: Token).ConfigureAwait(true);
		StepResponse<JsonArray> text = await hooked.ExecuteQueryV2Async("SELECT @Id AS id", parameters, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(2L, count.Data!.GetValue<long>());
		Assert.Equal($$"""[{"id":"{{ID}}"}]""", text.Data!.ToJsonString());
	}

	// The hook of the database guide
	private static void TextTypedByTheServer(DatabaseOptions options)
		=> options.ConfigureDbParameter = static parameter =>
		{
			if (parameter.Value is string)
			{
				((NpgsqlParameter)parameter).NpgsqlDbType = NpgsqlDbType.Unknown;
			}
		};

	// Row 4 is in the second batch, so the first batch has run when it fails. Npgsql says which command of a batch failed only when its connection string asks
	// for that, and without it the failure names the rows of the batch.
	[Theory]
	[InlineData(false, false, "Rows 3 to 4 of 5")]
	[InlineData(false, true, "Row 4 of 5")]
	[InlineData(true, false, "Row 4 of 5")]
	public async Task BulkInsert_WhenARowFails_InsertsNothingAndNamesTheRowsWithoutTheirValues(bool commandByCommand, bool failedCommandIncluded, string rows)
	{
		await CreateTableAsync().ConfigureAwait(true);
		DatabaseSteps steps = CreateSteps(options =>
		{
			if (commandByCommand)
			{
				options.ConfigureDbCommand = static _ => { };
			}

			options.ConnectionString = new NpgsqlConnectionStringBuilder(options.ConnectionString) { IncludeFailedBatchedCommand = failedCommandIncluded }.ConnectionString;
		});

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => steps.ExecuteBulkInsertV1Async(
			_table, ["v"], Keys("secret-5c2a", "b", "c", "secret-5c2a", "e"), batchSize: 2, Token)).ConfigureAwait(true);

		Assert.Equal($"{rows} could not be inserted and nothing was inserted (PostgresException, SQLSTATE 23505).", thrown.Message);
		AssertHoldsNoValue(thrown, "5c2a");
		Assert.Empty(await ReadAsync($"SELECT v FROM {_table}").ConfigureAwait(true));
	}

	// A trigger can put a value into the message itself, not only into the details.
	[Fact]
	public async Task BulkInsert_WhenTheServerQuotesAValueInItsMessage_FailsWithoutIt()
	{
		await CreateTableAsync().ConfigureAwait(true);
		await ExecuteAsync($"""
			CREATE FUNCTION {_table}_no() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'refused %', NEW.v; END $$;
			CREATE TRIGGER no BEFORE INSERT ON {_table} FOR EACH ROW EXECUTE FUNCTION {_table}_no()
			""").ConfigureAwait(true);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => CreateSteps().ExecuteBulkInsertV1Async(_table, ["v"], Keys("secret-5c2a"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("Row 1 of 1 could not be inserted and nothing was inserted (PostgresException, SQLSTATE P0001).", thrown.Message);
		AssertHoldsNoValue(thrown, "5c2a");
	}

	// A deferred constraint is checked at the commit, so this is a failure of the commit itself.
	[Fact]
	public async Task BulkInsert_WhenTheCommitFails_FailsWithoutValuesAndKeepsNothing()
	{
		await ExecuteAsync($"CREATE TABLE {_table} (v text NOT NULL UNIQUE DEFERRABLE INITIALLY DEFERRED)").ConfigureAwait(true);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => CreateSteps().ExecuteBulkInsertV1Async(_table, ["v"], Keys("secret-5c2a", "secret-5c2a"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("The bulk insert could not be committed (PostgresException, SQLSTATE 23505).", thrown.Message);
		AssertHoldsNoValue(thrown, "5c2a");
		Assert.Empty(await ReadAsync($"SELECT v FROM {_table}").ConfigureAwait(true));
	}

	// The batch of the step, which the command hook does not reach, gets the time limit in whole seconds too.
	[Theory]
	[InlineData(500, 1)]
	[InlineData(17_000, 17)]
	public async Task BulkInsert_WithACommandTimeout_GivesItsBatchWholeSeconds(int milliseconds, int seconds)
	{
		await CreateTableAsync().ConfigureAwait(true);

		await CreateSteps(options => options.CommandTimeout = TimeSpan.FromMilliseconds(milliseconds))
			.ExecuteBulkInsertV1Async(_table, ["v"], Keys("a"), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(seconds, _factory.LastBatchTimeout());
	}

	[Fact]
	public async Task BulkInsert_WithANegativeCommandTimeoutOfSeconds_IsRefusedByNpgsql()
	{
		await CreateTableAsync().ConfigureAwait(true);

		await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps(static options => options.CommandTimeout = TimeSpan.FromSeconds(-5))
			.ExecuteBulkInsertV1Async(_table, ["v"], Keys("a"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(await ReadAsync($"SELECT v FROM {_table}").ConfigureAwait(true));
	}

	[Fact]
	public async Task BulkInsert_IntoATableThatDoesNotExist_Fails()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => CreateSteps().ExecuteBulkInsertV1Async(_table, ["v"], Keys("a", "b"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("nothing was inserted (PostgresException, SQLSTATE 42P01).", thrown.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task BulkInsert_WithAHostileTableName_LeavesTheDatabaseAlone()
	{
		await CreateTableAsync().ConfigureAwait(true);

		await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps().ExecuteBulkInsertV1Async(
			$"{_table}\" (v) VALUES ('x'); DROP TABLE {_table}; --", ["v"], Keys("a"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Empty(await ReadAsync($"SELECT v FROM {_table}").ConfigureAwait(true));
	}

	[Fact]
	public async Task BulkInsert_WhenCanceledDuringABatch_ThrowsOperationCanceledAndKeepsNothing()
	{
		await CreateTableAsync().ConfigureAwait(true);
		await ExecuteAsync($"""
			CREATE FUNCTION {_table}_slow() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF NEW.v = 'slow' THEN PERFORM pg_sleep(60); END IF; RETURN NEW; END $$;
			CREATE TRIGGER slow BEFORE INSERT ON {_table} FOR EACH ROW EXECUTE FUNCTION {_table}_slow()
			""").ConfigureAwait(true);
		using CancellationTokenSource canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
		DatabaseSteps steps = CreateSteps(options => options.ConfigureDbParameter = parameter =>
		{
			if (parameter.Value is "slow")
			{
				canceled.CancelAfter(TimeSpan.FromMilliseconds(500));
			}
		});

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => steps.ExecuteBulkInsertV1Async(_table, ["v"], Keys("a", "slow"), batchSize: 1, canceled.Token)).ConfigureAwait(true);

		Assert.IsNotType<StepFailureException>(thrown);
		Assert.Empty(await ReadAsync($"SELECT v FROM {_table}").ConfigureAwait(true));
	}

	private void AssertHoldsNoValue(StepFailureException thrown, string value)
	{
		Assert.Null(thrown.InnerException);
		Assert.DoesNotContain(value, thrown.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(value, Assert.Single(_logger.Entries), StringComparison.Ordinal);
	}

	private static JsonArray Keys(params string[] keys) => [.. keys.Select(static key => (JsonNode)new JsonArray(key))];

	private DatabaseSteps CreateSteps(Action<DatabaseOptions>? configure = null)
	{
		DatabaseOptions options = new()
		{
			ProviderName = _factory.Name,
			ConnectionString = new NpgsqlConnectionStringBuilder(_server.RequireConnectionString()) { IncludeErrorDetail = true }.ConnectionString,
		};
		configure?.Invoke(options);
		return new DatabaseSteps(options, _logger, meterFactory: null);
	}

	private Task CreateTableAsync() => ExecuteAsync($"CREATE TABLE {_table} (v text NOT NULL PRIMARY KEY)");

	private async Task ExecuteAsync(string sql)
	{
		using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(_server.RequireConnectionString());
		using NpgsqlCommand command = dataSource.CreateCommand(sql);
		_ = await command.ExecuteNonQueryAsync(Token).ConfigureAwait(false);
	}

	private async Task<IReadOnlyList<string>> ReadAsync(string sql)
	{
		using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(_server.RequireConnectionString());
		using NpgsqlCommand command = dataSource.CreateCommand(sql);
		using NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token).ConfigureAwait(false);
		List<string> values = [];
		while (await reader.ReadAsync(Token).ConfigureAwait(false))
		{
			values.Add(reader.GetString(0));
		}

		return values;
	}
}
