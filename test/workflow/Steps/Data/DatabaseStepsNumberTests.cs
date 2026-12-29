// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Data.Internal;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// Fractions of a dispatched step against PostgreSQL, bound as <c>numeric</c>: exact into and out of <c>numeric</c> columns, and still usable against
/// <c>float8</c>, <c>real</c> and integer columns. Every expectation about a column is read back over a connection of its own.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The SQL of these tests is built from their own constants and table names.")]
public sealed class DatabaseStepsNumberTests : IClassFixture<PostgreSqlServerFixture>, IDisposable
{
	// One more significant digit than a double keeps
	private const string AMOUNT = "12345678901234.5678";

	// Each test has its own table, so that tests do not see each other's rows.
	private readonly string _table = $"n_{Guid.NewGuid():N}";
	private readonly PostgreSqlServerFixture _server;
	private readonly ExportFolder _folder = new();
	private readonly WrappingProviderFactory _factory = new(NpgsqlFactory.Instance);

	public DatabaseStepsNumberTests(PostgreSqlServerFixture server) => _server = server;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose()
	{
		_factory.Dispose();
		_folder.Dispose();
	}

	[Fact]
	public async Task Fraction_GoesThroughANumericColumnWithoutLosingADigit()
	{
		await ExecuteAsync($"CREATE TABLE {_table} (id bigint, v numeric(20, 4))").ConfigureAwait(true);
		DatabaseSteps steps = CreateSteps();

		await steps.ExecuteNonQueryV2Async($"INSERT INTO {_table} VALUES (1, @x)", Dispatched($$"""{"x":{{AMOUNT}}}"""), cancellationToken: Token)
			.ConfigureAwait(true);
		await steps.ExecuteTransactionV1Async([new($"INSERT INTO {_table} VALUES (2, @x)", Dispatched($$"""{"x":{{AMOUNT}}}"""))], cancellationToken: Token)
			.ConfigureAwait(true);
		await steps.ExecuteBulkInsertV1Async(_table, ["id", "v"], JsonSerializer.Deserialize<JsonArray>($"[[3,{AMOUNT}]]")!, cancellationToken: Token)
			.ConfigureAwait(true);
		StepResponse<JsonArray> rows = await steps.ExecuteQueryV2Async(
			$"SELECT v FROM {_table} WHERE v = @x ORDER BY id", Dispatched($$"""{"x":{{AMOUNT}}}"""), cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteExportV1Async(
			$"SELECT v FROM {_table} WHERE v = @x ORDER BY id", Dispatched($$"""{"x":{{AMOUNT}}}"""), CommandType.Text, DatabaseExportFormat.Csv,
			_folder.File("a.csv"), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal($$"""[{"v":{{AMOUNT}}},{"v":{{AMOUNT}}},{"v":{{AMOUNT}}}]""", rows.Data!.ToJsonString());
		Assert.Equal($"v\r\n{AMOUNT}\r\n{AMOUNT}\r\n{AMOUNT}\r\n", await File.ReadAllTextAsync(_folder.File("a.csv"), Token).ConfigureAwait(true));
		Assert.Equal([AMOUNT, AMOUNT, AMOUNT], await ReadAsync($"SELECT v::text FROM {_table} ORDER BY id").ConfigureAwait(true));
	}

	[Theory]
	[InlineData("f = @x")]
	[InlineData("f < @x + 0.05")]
	[InlineData("f BETWEEN @x - 0.01 AND @x + 0.01")]
	[InlineData("f = ANY(@xs)")]
	[InlineData("r = @x::real")]
	[InlineData("r < @x + 0.05")]
	public async Task Fraction_ComparesWithFloatColumns(string condition)
	{
		await ExecuteAsync($"CREATE TABLE {_table} (f double precision, r real); INSERT INTO {_table} VALUES (0.1, 0.1), (7, 7)").ConfigureAwait(true);

		StepResponse<JsonNode> count = await CreateSteps().ExecuteScalarV2Async(
			$"SELECT count(*) FROM {_table} WHERE {condition}", Dispatched("""{"x":0.1,"xs":[0.1,0.3]}"""), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal("1", count.Data!.ToJsonString());
	}

	// The parameter is stored into a column by the cast of the server, to the nearest double and real.
	[Fact]
	public async Task Fraction_GoesIntoFloatAndArrayColumns()
	{
		await ExecuteAsync($"CREATE TABLE {_table} (f double precision, r real, fs double precision[])").ConfigureAwait(true);

		await CreateSteps().ExecuteNonQueryV2Async(
			$"INSERT INTO {_table} VALUES (@f, @f, @fs)", Dispatched("""{"f":0.1,"fs":[0.1,2.5]}"""), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(["0.1|0.1|{0.1,2.5}"], await ReadAsync($"SELECT concat_ws('|', f, r, fs) FROM {_table}").ConfigureAwait(true));
	}

	// The server turns numeric into the double precision of an argument by itself.
	[Fact]
	public async Task Fraction_GoesIntoADoublePrecisionArgumentOfAProcedure()
	{
		await ExecuteAsync($"""
			CREATE TABLE {_table} (f double precision);
			CREATE PROCEDURE p_{_table}(value double precision) LANGUAGE sql AS 'INSERT INTO {_table} VALUES (value)'
			""").ConfigureAwait(true);

		await CreateSteps().ExecuteNonQueryV2Async($"p_{_table}", Dispatched("""{"value":0.1}"""), CommandType.StoredProcedure, Token).ConfigureAwait(true);

		Assert.Equal(["0.1"], await ReadAsync($"SELECT f::text FROM {_table}").ConfigureAwait(true));
	}

	// Past the range of decimal a number stays a double, and below its smallest step too.
	[Theory]
	[InlineData("1.5e300", "double precision", "1.5e+300")]
	[InlineData("-2.5e-300", "double precision", "-2.5e-300")]
	[InlineData("1e-30", "double precision", "1e-30")]
	[InlineData("79228162514264337593543950335", "numeric", "79228162514264337593543950335")]
	[InlineData("0.0000000000000000000000000001", "numeric", "0.0000000000000000000000000001")]
	[InlineData("18446744073709551615", "numeric", "18446744073709551615")]
	[InlineData("1e5", "integer", "100000")]
	[InlineData("2.50", "text", "2.50")]
	public async Task Number_ThatIsVeryLargeOrSmall_GoesIntoItsColumn(string number, string type, string stored)
	{
		await ExecuteAsync($"CREATE TABLE {_table} (v {type})").ConfigureAwait(true);

		await CreateSteps().ExecuteNonQueryV2Async($"INSERT INTO {_table} VALUES (@x)", Dispatched($$"""{"x":{{number}}}"""), cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal([stored], await ReadAsync($"SELECT v::text FROM {_table}").ConfigureAwait(true));
	}

	// A comparison with an integer column is exact, and a function that exists for numeric only takes the parameter.
	[Theory]
	[InlineData("SELECT count(*) FROM (VALUES (1), (2), (3)) AS t(n) WHERE n < @x", "2")]
	[InlineData("SELECT round(@x, 1)", "2.5")]
	[InlineData("SELECT @x", "2.50")]
	[InlineData("SELECT pg_typeof(@x)::text", "\"numeric\"")]
	[InlineData("SELECT sin(@x) > 0", "true")]
	[InlineData("SELECT 1 / @x", "0.40000000000000000000")]
	[InlineData("SELECT ARRAY[1.5, 2.5]::float8[] @> ARRAY[@x]::float8[]", "true")]
	public async Task Fraction_InAnExpression_IsNumeric(string command, string result)
	{
		StepResponse<JsonNode> response = await CreateSteps().ExecuteScalarV2Async(command, Dispatched("""{"x":2.50}"""), cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal(result, response.Data!.ToJsonString());
	}

	// Where an operator takes two arrays of one type, the server does not turn numeric[] into float8[] by itself.
	[Fact]
	public async Task FractionList_AgainstAFloatArray_NeedsACast()
	{
		const string COMMAND = "SELECT ARRAY[1.5, 2.5]::float8[] @> @xs";

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => CreateSteps().ExecuteScalarV2Async(COMMAND, Dispatched("""{"xs":[2.5]}"""), cancellationToken: Token)).ConfigureAwait(true);
		StepResponse<JsonNode> cast = await CreateSteps().ExecuteScalarV2Async(
			COMMAND + "::float8[]", Dispatched("""{"xs":[2.5]}"""), cancellationToken: Token).ConfigureAwait(true);

		Assert.Contains("42883", thrown.Message, StringComparison.Ordinal);
		Assert.Equal("true", cast.Data!.ToJsonString());
	}

	private static Dictionary<string, object?> Dispatched(string json) => JsonSerializer.Deserialize<Dictionary<string, object?>>(json)!;

	private DatabaseSteps CreateSteps()
		=> new(
			new DatabaseOptions { ProviderName = _factory.Name, ConnectionString = _server.RequireConnectionString(), AllowedRoots = { _folder.Allowed } },
			new RecordingLogger(),
			meterFactory: null);

	private async Task ExecuteAsync(string command)
	{
		NpgsqlConnection connection = new(_server.RequireConnectionString());
		await using (connection.ConfigureAwait(true))
		{
			await connection.OpenAsync(Token).ConfigureAwait(true);
			NpgsqlCommand dbCommand = new(command, connection);
			await using (dbCommand.ConfigureAwait(true))
			{
				await dbCommand.ExecuteNonQueryAsync(Token).ConfigureAwait(true);
			}
		}
	}

	private async Task<List<string>> ReadAsync(string query)
	{
		List<string> values = [];
		NpgsqlConnection connection = new(_server.RequireConnectionString());
		await using (connection.ConfigureAwait(true))
		{
			await connection.OpenAsync(Token).ConfigureAwait(true);
			NpgsqlCommand command = new(query, connection);
			await using (command.ConfigureAwait(true))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token).ConfigureAwait(true);
				await using (reader.ConfigureAwait(true))
				{
					while (await reader.ReadAsync(Token).ConfigureAwait(true))
					{
						values.Add(reader.GetString(0));
					}
				}
			}
		}

		return values;
	}
}
