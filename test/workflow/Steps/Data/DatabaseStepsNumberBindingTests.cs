// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Data.Sqlite;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// What every Database step binds for a number of its input: a whole number as <see cref="long"/>, a fraction as <see cref="decimal"/>, and as
/// <see cref="double"/> only a number that <see cref="decimal"/> cannot hold as exactly as that: one past its range, or one so small that it would be cut. The
/// values are taken at the parameter hook, so no server is needed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The SQL of these tests is built from their own constants.")]
public sealed class DatabaseStepsNumberBindingTests : IDisposable
{
	private readonly string _connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
	private readonly WrappingProviderFactory _factory = new(SqliteFactory.Instance);
	private readonly ExportFolder _folder = new();
	private readonly SqliteConnection _keeper;
	private readonly List<object?> _bound = [];

	// The database lives as long as one connection to it is open.
	public DatabaseStepsNumberBindingTests()
	{
		_keeper = new SqliteConnection(_connectionString);
		_keeper.Open();
		using SqliteCommand create = _keeper.CreateCommand();
		create.CommandText = "CREATE TABLE t (v)";
		create.ExecuteNonQuery();
	}

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose()
	{
		_keeper.Dispose();
		_factory.Dispose();
		_folder.Dispose();
	}

	// The expected value is written as invariant text with the name of its type, since attributes take no decimal.
	[Theory]
	[InlineData("12345678901234.5678", "Decimal 12345678901234.5678")]
	[InlineData("0.1", "Decimal 0.1")]
	[InlineData("-2.50", "Decimal -2.50")]
	[InlineData("0.0", "Decimal 0.0")]
	[InlineData("1e5", "Decimal 100000")]
	[InlineData("1.5E-3", "Decimal 0.0015")]
	[InlineData("-1.25e+2", "Decimal -125")]
	[InlineData("1e-28", "Decimal 0.0000000000000000000000000001")]
	[InlineData("0.12345678901234567890123456789012", "Decimal 0.1234567890123456789012345679")]
	[InlineData("18446744073709551615", "Decimal 18446744073709551615")]
	[InlineData("79228162514264337593543950335", "Decimal 79228162514264337593543950335")]
	[InlineData("42", "Int64 42")]
	[InlineData("-9223372036854775808", "Int64 -9223372036854775808")]
	[InlineData("1e29", "Double 1E+29")]
	[InlineData("-1e300", "Double -1E+300")]
	[InlineData("1e-30", "Double 1E-30")]
	[InlineData("1.23456789012345e-20", "Double 1.23456789012345E-20")]
	[InlineData("5e-324", "Double 5E-324")]
	public async Task Parameter_WithANumber_IsBoundByItsSizeAndForm(string number, string expected)
	{
		await ScalarAsync(Dispatched($$"""{"x":{{number}}}""")).ConfigureAwait(true);

		Assert.Equal(expected, Describe(Assert.Single(_bound)));
	}

	// A list takes the narrowest type that holds all its numbers. It is taken at the hook, before the provider refuses a list.
	[Theory]
	[InlineData("[1,2]", "Int64 1; Int64 2")]
	[InlineData("[1.5,2]", "Decimal 1.5; Decimal 2")]
	[InlineData("[1,2.5]", "Decimal 1; Decimal 2.5")]
	[InlineData("[1.5,1e300]", "Double 1.5; Double 1E+300")]
	public async Task Parameter_WithAListOfNumbers_IsBoundAsOneType(string list, string expected)
	{
		await Assert.ThrowsAsync<StepFailureException>(() => ScalarAsync(Dispatched($$"""{"x":{{list}}}"""))).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => ScalarAsync(new() { ["x"] = JsonNode.Parse(list) })).ConfigureAwait(true);

		Assert.Equal([expected, expected], _bound.Select(Elements));
	}

	// A caller in the same process can build a list from .NET numbers of several types.
	[Fact]
	public async Task Parameter_WithAListBuiltInProcess_IsBoundAsDecimals()
	{
		await Assert.ThrowsAsync<StepFailureException>(() => ScalarAsync(new() { ["x"] = new JsonArray(1.5, 2, 0.25m, 0.5f) })).ConfigureAwait(true);

		Assert.Equal("Decimal 1.5; Decimal 2; Decimal 0.25; Decimal 0.5", Elements(Assert.Single(_bound)));
	}

	[Fact]
	public async Task EveryStep_BindsAFractionAsDecimal()
	{
		Dictionary<string, object?> parameters = Dispatched("""{"x":0.5}""");
		DatabaseSteps steps = CreateSteps();

		await steps.ExecuteQueryV2Async("SELECT @x", parameters, cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteNonQueryV2Async("INSERT INTO t VALUES (@x)", parameters, cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteScalarV2Async("SELECT @x", parameters, cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteTransactionV1Async([new("INSERT INTO t VALUES (@x)", parameters)], cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteBulkInsertV1Async("t", ["v"], JsonSerializer.Deserialize<JsonArray>("[[0.5]]")!, cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteBulkInsertV1Async("t", ["v"], [new JsonArray(0.5)], cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteExportV1Async("SELECT @x AS a", parameters, CommandType.Text, DatabaseExportFormat.Csv, _folder.File("a.csv"), cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal(Enumerable.Repeat("Decimal 0.5", 7), _bound.Select(Describe));
	}

	// SQLite has no decimal type, and its provider binds a decimal as text, which compares greater than every number. A column converts it by its type; an
	// expression does not. A host that needs numbers there turns the value back in the parameter hook.
	[Theory]
	[InlineData(false, "text", 0L)]
	[InlineData(true, "real", 1L)]
	public async Task Sqlite_BindsADecimalAsTextUnlessTheHookChangesIt(bool hook, string type, long smaller)
	{
		DatabaseSteps steps = CreateSteps(hook ? DecimalAsDouble : static _ => { });

		StepResponse<JsonArray> response = await steps.ExecuteQueryV2Async(
			"SELECT typeof(@x) AS type, @x < 1000000 AS smaller", Dispatched("""{"x":1.5}"""), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal($$"""[{"type":"{{type}}","smaller":{{smaller}}}]""", response.Data!.ToJsonString());
	}

	// In an expression the text of a decimal is greater than every number, so the condition holds for every row. The hook turns it back into a number.
	[Theory]
	[InlineData(false, 0L)]
	[InlineData(true, 2L)]
	public async Task Sqlite_ComparesAnExpressionWithADecimalOnlyThroughTheHook(bool hook, long left)
	{
		DatabaseSteps steps = CreateSteps(hook ? DecimalAsDouble : static _ => { });
		await steps.ExecuteNonQueryV2Async("INSERT INTO t VALUES (1), (5), (9)", cancellationToken: Token).ConfigureAwait(true);

		await steps.ExecuteNonQueryV2Async("DELETE FROM t WHERE v - 1 < @x", Dispatched("""{"x":1.5}"""), cancellationToken: Token).ConfigureAwait(true);

		StepResponse<JsonNode> count = await steps.ExecuteScalarV2Async("SELECT count(*) FROM t", cancellationToken: Token).ConfigureAwait(true);
		Assert.Equal(left, count.Data!.GetValue<long>());
	}

	// The hook of the database guide for SQLite
	private static void DecimalAsDouble(DbParameter parameter)
	{
		if (parameter.Value is decimal fraction)
		{
			parameter.Value = (double)fraction;
		}
	}

	// The shape of the parameters of a dispatched step, which get their values back from JSON
	private static Dictionary<string, object?> Dispatched(string json) => JsonSerializer.Deserialize<Dictionary<string, object?>>(json)!;

	private static string Describe(object? value) => string.Create(CultureInfo.InvariantCulture, $"{value?.GetType().Name} {value}");

	private static string Elements(object? list) => string.Join("; ", ((System.Collections.IEnumerable)list!).Cast<object?>().Select(Describe));

	private Task<StepResponse<JsonNode>> ScalarAsync(Dictionary<string, object?> parameters)
		=> CreateSteps().ExecuteScalarV2Async("SELECT @x", parameters, cancellationToken: Token);

	private DatabaseSteps CreateSteps(Action<DbParameter>? hook = null)
	{
		DatabaseOptions options = new()
		{
			ProviderName = _factory.Name,
			ConnectionString = _connectionString,
			AllowedRoots = { _folder.Allowed },
			ConfigureDbParameter = hook ?? (parameter => _bound.Add(parameter.Value)),
		};
		return new DatabaseSteps(options, new RecordingLogger(), meterFactory: null);
	}
}
