// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Data.Internal;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// An array column of PostgreSQL in a <c>Database/Query</c> or <c>Database/Scalar</c> result is a JSON array, with each element converted as a single value of
/// its type is.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The SQL of these tests is built from their own constants.")]
public sealed class DatabaseStepsArrayTests : IClassFixture<PostgreSqlServerFixture>, IDisposable
{
	private readonly PostgreSqlServerFixture _server;
	private readonly WrappingProviderFactory _factory = new(NpgsqlFactory.Instance);

	public DatabaseStepsArrayTests(PostgreSqlServerFixture server) => _server = server;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _factory.Dispose();

	// The expected element is what the step itself returns for the value alone. The mode lets Npgsql read the null beside it out of an array of a value type.
	[Theory]
	[InlineData("true")]
	[InlineData("(-2)::smallint")]
	[InlineData("42")]
	[InlineData("9223372036854775807::bigint")]
	[InlineData("1.5::float4")]
	[InlineData("(-1.5)::float8")]
	[InlineData("1234567.5000::numeric(12,4)")]
	[InlineData("'a,b {c}'::text")]
	[InlineData("'11111111-2222-3333-4444-555555555555'::uuid")]
	[InlineData("DATE '2026-03-04'")]
	[InlineData("TIME '05:06:07.5'")]
	[InlineData("TIMESTAMP '2026-03-04 05:06:07'")]
	[InlineData("TIMESTAMPTZ '2026-03-04 05:06:07+02'")]
	[InlineData("INTERVAL '-1 day -02:03:04'")]
	[InlineData("'\\xfbef'::bytea")]
	[InlineData("'{\"a\": [1]}'::jsonb")]
	[InlineData("'10.0.0.1'::inet")]
	public async Task Query_OfAnArray_ConvertsEachElementAsASingleValue(string value)
	{
		StepResponse<JsonArray> response = await CreateSteps(";Array Nullability Mode=Always").ExecuteQueryV2Async(
			$"SELECT {value} AS one, ARRAY[{value}, NULL] AS many", cancellationToken: Token).ConfigureAwait(true);

		JsonObject row = response.Data![0]!.AsObject();
		string one = row["one"]!.ToJsonString();
		Assert.Equal($"[{one},null]", row["many"]!.ToJsonString());
	}

	// Lower bounds other than 1 are part of a PostgreSQL array, and JSON has no place for them.
	[Theory]
	[InlineData("ARRAY[1, 2, 3]", "[1,2,3]")]
	[InlineData("'{}'::int[]", "[]")]
	[InlineData("ARRAY['a', NULL, '']", "[\"a\",null,\"\"]")]
	[InlineData("ARRAY[[1,2,3],[4,5,6]]", "[[1,2,3],[4,5,6]]")]
	[InlineData("ARRAY[[['a'],['b']],[['c'],[NULL]]]", "[[[\"a\"],[\"b\"]],[[\"c\"],[null]]]")]
	[InlineData("'[0:1]={1,2}'::int[]", "[1,2]")]
	[InlineData("'[-1:0][5:6]={{1,2},{3,4}}'::int[]", "[[1,2],[3,4]]")]
	[InlineData("ARRAY['\\x01'::bytea, '\\x0203'::bytea]", "[\"AQ==\",\"AgM=\"]")]
	public async Task QueryAndScalar_OfAnArray_ReturnAJsonArray(string value, string expected)
	{
		DatabaseSteps steps = CreateSteps();

		StepResponse<JsonArray> rows = await steps.ExecuteQueryV2Async($"SELECT {value} AS a", cancellationToken: Token).ConfigureAwait(true);
		StepResponse<JsonNode> scalar = await steps.ExecuteScalarV2Async($"SELECT {value}", cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal(expected, rows.Data![0]!["a"]!.ToJsonString());
		Assert.Equal(expected, scalar.Data!.ToJsonString());
	}

	[Fact]
	public async Task QueryAndScalar_OfANullArray_ReturnNull()
	{
		DatabaseSteps steps = CreateSteps();

		StepResponse<JsonArray> rows = await steps.ExecuteQueryV2Async("SELECT NULL::int[] AS a", cancellationToken: Token).ConfigureAwait(true);
		StepResponse<JsonNode> scalar = await steps.ExecuteScalarV2Async("SELECT NULL::int[]", cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal("""[{"a":null}]""", rows.Data!.ToJsonString());
		Assert.Null(scalar.Data);
	}

	// Npgsql reads a null out of an array of a value type only when its connection string asks for that.
	[Theory]
	[InlineData("Always")]
	[InlineData("PerInstance")]
	public async Task Query_OfAnArrayWithANull_WritesItWhereNpgsqlReadsOne(string mode)
	{
		StepResponse<JsonArray> response = await CreateSteps($";Array Nullability Mode={mode}").ExecuteQueryV2Async(
			"SELECT ARRAY[1, NULL] AS a, ARRAY[[1, NULL]] AS grid, ARRAY[2] AS whole", cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal("""[{"a":[1,null],"grid":[[1,null]],"whole":[2]}]""", response.Data!.ToJsonString());
	}

	[Fact]
	public async Task Query_OfAnArrayWithANull_FailsWithTheDefaultsOfNpgsql()
		=> await Assert.ThrowsAsync<StepFailureException>(
			() => CreateSteps().ExecuteQueryV2Async("SELECT ARRAY[1, NULL] AS a", cancellationToken: Token)).ConfigureAwait(true);

	private DatabaseSteps CreateSteps(string settings = "")
	{
		DatabaseOptions options = new() { ProviderName = _factory.Name, ConnectionString = _server.RequireConnectionString() + settings };
		return new DatabaseSteps(options, new RecordingLogger(), meterFactory: null);
	}
}
