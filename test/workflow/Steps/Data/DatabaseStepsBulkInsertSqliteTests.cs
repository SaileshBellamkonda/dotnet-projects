// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Data.Sqlite;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// The <c>Database/BulkInsert</c> step against SQLite in memory, a provider without <see cref="DbBatch"/>: it inserts one command for each row. Every expectation is
/// read back over a connection of its own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The SQL of these tests is built from their own constants.")]
public sealed class DatabaseStepsBulkInsertSqliteTests : IDisposable
{
	private readonly string _connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
	private readonly WrappingProviderFactory _factory = new(SqliteFactory.Instance);
	private readonly RecordingLogger _logger = new();
	private readonly SqliteConnection _keeper;

	// The database lives as long as one connection to it is open.
	public DatabaseStepsBulkInsertSqliteTests()
	{
		_keeper = new SqliteConnection(_connectionString);
		_keeper.Open();
		Execute("""CREATE TABLE "order" ("select" TEXT NOT NULL PRIMARY KEY, n INTEGER, x REAL, note TEXT)""");
	}

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose()
	{
		_keeper.Dispose();
		_factory.Dispose();
	}

	[Fact]
	public async Task BulkInsert_WithReservedWordsAsNames_QuotesThemAndBindsEveryValue()
	{
		const string HOSTILE = "x'); DROP TABLE \"order\"; --";
		List<string> texts = [];
		DatabaseSteps steps = CreateSteps(options => options.ConfigureDbCommand = command => texts.Add(command.CommandText));

		StepResponse<DatabaseBulkInsertResultV1> response = await steps.ExecuteBulkInsertV1Async(
			"order", ["select", "n", "x", "note"],
			[new JsonArray("a", 7, 1.5, null), new JsonArray(HOSTILE, 8, null, "n")],
			cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(StepCode.Success, response.Code);
		Assert.Equal(2, response.Data!.RowsInserted);
		Assert.Equal(["a|7|1.5|null", $"{HOSTILE}|8|null|n"], Read());
		Assert.All(texts, static text => Assert.Equal("""INSERT INTO "order" ("select", "n", "x", "note") VALUES (@p0, @p1, @p2, @p3)""", text));
		Assert.Equal(2, texts.Count);
		Assert.Equal(0, _factory.Batches);
	}

	// The third row repeats the key of the first one, which is in an earlier batch.
	[Fact]
	public async Task BulkInsert_WhenARowFails_InsertsNothingAndNamesTheRowWithoutItsValues()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps().ExecuteBulkInsertV1Async(
			"order", ["select"],
			[new JsonArray("secret-5c2a"), new JsonArray("b"), new JsonArray("secret-5c2a"), new JsonArray("d")],
			batchSize: 2,
			cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("Row 3 of 4 could not be inserted and nothing was inserted (SqliteException).", thrown.Message);
		Assert.Null(thrown.InnerException);
		Assert.DoesNotContain("5c2a", thrown.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("5c2a", Assert.Single(_logger.Entries), StringComparison.Ordinal);
		Assert.Empty(Read());
	}

	// A value that cannot be bound fails like a row the database refuses, here an array of mixed types.
	[Fact]
	public async Task BulkInsert_WhenAValueCannotBeBound_InsertsNothing()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps().ExecuteBulkInsertV1Async(
			"order", ["select"], [new JsonArray("a"), new JsonArray(new JsonArray(1, "mixed-77aa"))], cancellationToken: Token)).ConfigureAwait(true);

		Assert.StartsWith("Row 2 of 2 could not be inserted and nothing was inserted (", thrown.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("77aa", thrown.ToString(), StringComparison.Ordinal);
		Assert.Empty(Read());
	}

	[Fact]
	public async Task BulkInsert_WithAsManyRowsAsTheLimit_InsertsThem()
	{
		StepResponse<DatabaseBulkInsertResultV1> response = await CreateSteps(options => options.MaxBulkRows = 2)
			.ExecuteBulkInsertV1Async("order", ["select"], [new JsonArray("a"), new JsonArray("b")], cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(2, response.Data!.RowsInserted);
	}

	[Fact]
	public async Task BulkInsert_WithNoLimit_InsertsMoreThanTheDefaultLimitAllows()
	{
		int count = DatabaseOptions.DEFAULT_MAX_BULK_ROWS + 1;
		JsonArray rows = [.. Enumerable.Range(0, count).Select(static row => (JsonNode)new JsonArray($"k{row}"))];

		StepResponse<DatabaseBulkInsertResultV1> response = await CreateSteps(options => options.MaxBulkRows = null)
			.ExecuteBulkInsertV1Async("order", ["select"], rows, cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(count, response.Data!.RowsInserted);
	}

	private DatabaseSteps CreateSteps(Action<DatabaseOptions>? configure = null)
	{
		DatabaseOptions options = new() { ProviderName = _factory.Name, ConnectionString = _connectionString };
		configure?.Invoke(options);
		return new DatabaseSteps(options, _logger, meterFactory: null);
	}

	private void Execute(string sql)
	{
		using SqliteCommand command = _keeper.CreateCommand();
		command.CommandText = sql;
		_ = command.ExecuteNonQuery();
	}

	private List<string> Read()
	{
		using SqliteCommand command = _keeper.CreateCommand();
		command.CommandText = """SELECT "select", n, x, note FROM "order" ORDER BY rowid""";
		using SqliteDataReader reader = command.ExecuteReader();
		List<string> rows = [];
		while (reader.Read())
		{
			rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(
				column => reader.IsDBNull(column) ? "null" : Convert.ToString(reader.GetValue(column), CultureInfo.InvariantCulture))));
		}

		return rows;
	}
}
