// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Data.Sqlite;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>What the <c>Database/BulkInsert</c> step refuses before it reaches a database, which needs no server.</summary>
/// <remarks>The connection string cannot be used, so a step that got as far as the connection would fail with another message.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseStepsBulkInsertInputTests
{
	private const string UNUSABLE = "not a connection string";

	static DatabaseStepsBulkInsertInputTests()
		=> DbProviderFactories.RegisterFactory("Npgsql", NpgsqlFactory.Instance);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// A name is ASCII letters, digits and underscores, does not start with a digit and has at most 63 characters.
	public static TheoryData<string?> HostileNames => new()
	{
		(string?)null,
		"",
		" ",
		"t; DROP TABLE u",
		"t\"; DROP TABLE u; --",
		"t]",
		"t`",
		"t'",
		"a b",
		"t\n",
		"1t",
		"t-u",
		"t$",
		"tëst",
		"ｔ",
		"t\0",
		new string('a', 64),
	};

	[Theory]
	[MemberData(nameof(HostileNames))]
	[InlineData("a.b.c")]
	[InlineData(".t")]
	[InlineData("s.")]
	[InlineData("s..t")]
	public async Task BulkInsert_WithAHostileTableName_FailsBeforeItConnectsWithoutRepeatingIt(string? table)
	{
		StepFailureException thrown = await FailAsync(table!, ["v"], Rows(1, 1)).ConfigureAwait(true);

		Assert.Equal(
			"The table name of the bulk insert is not allowed. A name, and a schema name before a dot, is an ASCII letter or underscore followed by letters, digits and underscores, at most 63 characters.",
			thrown.Message);
	}

	[Theory]
	[MemberData(nameof(HostileNames))]
	[InlineData("s.v")]
	public async Task BulkInsert_WithAHostileColumnName_FailsBeforeItConnectsWithoutRepeatingIt(string? column)
	{
		StepFailureException thrown = await FailAsync("t", ["v", column!], Rows(1, 2)).ConfigureAwait(true);

		Assert.Equal(
			"Column 2 of 2 has a name that is not allowed. A column name is an ASCII letter or underscore followed by letters, digits and underscores, at most 63 characters.",
			thrown.Message);
	}

	// Most databases take "a" and "A" for one column, and SQLite accepts a column twice and keeps one of the values.
	[Theory]
	[InlineData("v", "v")]
	[InlineData("v", "V")]
	public async Task BulkInsert_WithAColumnNamedTwice_FailsBeforeItConnects(string first, string second)
	{
		StepFailureException thrown = await FailAsync("t", [first, second], Rows(1, 2)).ConfigureAwait(true);

		Assert.Equal("Column 2 of 2 repeats the name of an earlier column.", thrown.Message);
	}

	[Fact]
	public async Task BulkInsert_WithoutAColumn_FailsBeforeItConnects()
	{
		StepFailureException empty = await FailAsync("t", [], Rows(1, 0)).ConfigureAwait(true);
		StepFailureException missing = await FailAsync("t", null!, Rows(1, 0)).ConfigureAwait(true);

		Assert.Equal("Database/BulkInsert needs at least one column.", empty.Message);
		Assert.Equal(empty.Message, missing.Message);
	}

	// The second row is the odd one: too short, too long, no array at all, or missing.
	[Theory]
	[InlineData("""[["a","b"],["a"]]""")]
	[InlineData("""[["a","b"],["a","b","c"]]""")]
	[InlineData("""[["a","b"],{"v":"a","w":"b"}]""")]
	[InlineData("""[["a","b"],"ab"]""")]
	[InlineData("""[["a","b"],null]""")]
	public async Task BulkInsert_WithARowThatDoesNotFitTheColumns_FailsBeforeItConnects(string rows)
	{
		StepFailureException thrown = await FailAsync("t", ["v", "w"], JsonNode.Parse(rows)!.AsArray()).ConfigureAwait(true);

		Assert.Equal("Row 2 of 2 is not an array of 2 values, one for each column.", thrown.Message);
	}

	[Fact]
	public async Task BulkInsert_WithoutRowsArray_FailsBeforeItConnects()
	{
		StepFailureException thrown = await FailAsync("t", ["v"], null!).ConfigureAwait(true);

		Assert.Equal("Database/BulkInsert needs an array of rows.", thrown.Message);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task BulkInsert_WithABatchSizeBelowOne_FailsBeforeItConnects(int batchSize)
	{
		StepFailureException thrown = await FailAsync("t", ["v"], Rows(1, 1), batchSize).ConfigureAwait(true);

		Assert.Equal("The batch size of a bulk insert must be at least 1.", thrown.Message);
	}

	[Theory]
	[InlineData(null, 100_001, "The bulk insert has 100001 rows, more than DatabaseOptions.MaxBulkRows (100000).")]
	[InlineData(2, 3, "The bulk insert has 3 rows, more than DatabaseOptions.MaxBulkRows (2).")]
	public async Task BulkInsert_WithMoreRowsThanTheLimit_FailsBeforeItConnects(int? limit, int count, string expected)
	{
		DatabaseOptions options = new() { ProviderName = "Npgsql", ConnectionString = UNUSABLE };
		if (limit is not null)
		{
			options.MaxBulkRows = limit;
		}

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => CreateSteps(options).ExecuteBulkInsertV1Async("t", ["v"], Rows(count, 1), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal(expected, thrown.Message);
	}

	[Fact]
	public void DatabaseOptions_ByDefault_AllowOneHundredThousandBulkRows()
		=> Assert.Equal(100_000, new DatabaseOptions().MaxBulkRows);

	[Fact]
	public void DatabaseSteps_WithABulkRowLimitBelowOne_IsRefused()
		=> Assert.Throws<ArgumentOutOfRangeException>(() => CreateSteps(new DatabaseOptions { ProviderName = "Npgsql", ConnectionString = UNUSABLE, MaxBulkRows = 0 }));

	[Fact]
	public async Task BulkInsert_WithoutARow_InsertsNothingAndDoesNotConnect()
	{
		DatabaseSteps steps = CreateSteps(new DatabaseOptions { ProviderName = "Npgsql", ConnectionString = UNUSABLE });

		StepResponse<DatabaseBulkInsertResultV1> response = await steps.ExecuteBulkInsertV1Async("t", ["v"], [], cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(0, response.Data!.RowsInserted);
	}

	// The factory of SQLite has no command builder, so nothing can quote its names.
	[Fact]
	public async Task BulkInsert_WithAProviderWithoutACommandBuilder_FailsBeforeItConnects()
	{
		string name = $"test-{Guid.NewGuid():N}";
		DbProviderFactories.RegisterFactory(name, SqliteFactory.Instance);
		try
		{
			DatabaseSteps steps = CreateSteps(new DatabaseOptions { ProviderName = name, ConnectionString = UNUSABLE });

			StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
				() => steps.ExecuteBulkInsertV1Async("t", ["v"], Rows(1, 1), cancellationToken: Token)).ConfigureAwait(true);

			Assert.Equal($"The '{name}' DB provider has no command builder to quote the names of a bulk insert.", thrown.Message);
		}
		finally
		{
			DbProviderFactories.UnregisterFactory(name);
		}
	}

	// An unquoted semicolon in a password makes its rest a keyword, which Npgsql quotes in its error message.
	[Fact]
	public async Task BulkInsert_WithAConnectionStringTheProviderRefuses_FailsWithoutItsText()
	{
		RecordingLogger logger = new();
		DatabaseSteps steps = CreateSteps(new DatabaseOptions { ProviderName = "Npgsql", ConnectionString = "Host=127.0.0.1;Password=first-9c1d;second-4b7e=1" }, logger);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.ExecuteBulkInsertV1Async("t", ["v"], Rows(1, 1), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal("The database connection could not be opened (ArgumentException).", thrown.Message);
		Assert.Null(thrown.InnerException);
		foreach (string text in new[] { thrown.ToString(), Assert.Single(logger.Entries) })
		{
			Assert.DoesNotContain("4b7e", text, StringComparison.OrdinalIgnoreCase);
		}
	}

	[Fact]
	public async Task BulkInsert_WithAnAlreadyCanceledToken_ThrowsOperationCanceledNotStepFailure()
	{
		DatabaseSteps steps = CreateSteps(new DatabaseOptions { ProviderName = "Npgsql", ConnectionString = "Host=127.0.0.1;Port=1;Username=u;Password=p" });
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync().ConfigureAwait(true);

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => steps.ExecuteBulkInsertV1Async("t", ["v"], Rows(1, 1), cancellationToken: canceled.Token)).ConfigureAwait(true);

		Assert.IsNotType<StepFailureException>(thrown);
	}

	private static Task<StepFailureException> FailAsync(string table, IReadOnlyList<string> columns, JsonArray rows, int batchSize = 500)
	{
		DatabaseSteps steps = CreateSteps(new DatabaseOptions { ProviderName = "Npgsql", ConnectionString = UNUSABLE });
		return Assert.ThrowsAsync<StepFailureException>(() => steps.ExecuteBulkInsertV1Async(table, columns, rows, batchSize, Token));
	}

	private static JsonArray Rows(int count, int width)
		=> [.. Enumerable.Range(0, count).Select(_ => (JsonNode)new JsonArray([.. Enumerable.Range(0, width).Select(column => (JsonNode?)JsonValue.Create(column))]))];

	private static DatabaseSteps CreateSteps(DatabaseOptions options, RecordingLogger? logger = null)
		=> new(options, logger ?? new RecordingLogger(), meterFactory: null);
}
