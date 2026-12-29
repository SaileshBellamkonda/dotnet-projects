// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Data.Internal;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// The JSON forms of dates, times, durations, bit strings and <c>hstore</c> values of PostgreSQL in a <c>Database/Query</c> or <c>Database/Scalar</c>
/// result. Dates, times, durations, bit strings and <c>hstore</c> have the form that <c>Database/Export</c> writes, and no form depends on the culture.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The SQL of these tests is built from their own constants.")]
public sealed class DatabaseStepsFormTests : IClassFixture<PostgreSqlServerFixture>, IDisposable
{
	private readonly PostgreSqlServerFixture _server;
	private readonly WrappingProviderFactory _factory = new(NpgsqlFactory.Instance);
	private readonly ExportFolder _folder = new();

	public DatabaseStepsFormTests(PostgreSqlServerFixture server) => _server = server;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose()
	{
		_factory.Dispose();
		_folder.Dispose();
	}

	// Npgsql reads an infinite date or timestamp as the largest or smallest value of .NET, a timestamp with time zone without a mark of UTC. A bit(1) is a
	// boolean to Npgsql.
	[Theory]
	[InlineData("DATE '2026-03-04'", "\"2026-03-04\"")]
	[InlineData("DATE 'infinity'", "\"9999-12-31\"")]
	[InlineData("DATE '-infinity'", "\"0001-01-01\"")]
	[InlineData("TIME '00:00'", "\"00:00:00.0000000\"")]
	[InlineData("TIME '05:06:07.5'", "\"05:06:07.5000000\"")]
	[InlineData("TIME '23:59:59.999999'", "\"23:59:59.9999990\"")]
	[InlineData("INTERVAL '0'", "\"00:00:00\"")]
	[InlineData("INTERVAL '-1 day -02:03:04'", "\"-1.02:03:04\"")]
	[InlineData("INTERVAL '400 days 04:05:06.789'", "\"400.04:05:06.7890000\"")]
	[InlineData("INTERVAL '-00:00:00.000001'", "\"-00:00:00.0000010\"")]
	[InlineData("INTERVAL '1 day -02:00:00'", "\"22:00:00\"")]
	[InlineData("B'1010'::bit(4)", "\"1010\"")]
	[InlineData("B'00101'::varbit", "\"00101\"")]
	[InlineData("B''::varbit", "\"\"")]
	[InlineData("B'1'::bit(1)", "true")]
	[InlineData("'b=>NULL, a=>\"x y\"'::hstore", "{\"a\":\"x y\",\"b\":null}")]
	[InlineData("''::hstore", "{}")]
	[InlineData("ARRAY[DATE '2026-03-04', NULL]", "[\"2026-03-04\",null]")]
	[InlineData("ARRAY[[TIME '05:06', TIME '05:06:07.000001']]", "[[\"05:06:00.0000000\",\"05:06:07.0000010\"]]")]
	[InlineData("ARRAY[INTERVAL '-3 days']", "[\"-3.00:00:00\"]")]
	[InlineData("ARRAY[B'10'::varbit, B'1'::varbit]", "[\"10\",\"1\"]")]
	[InlineData("ARRAY['a=>1'::hstore, NULL]", "[{\"a\":\"1\"},null]")]
	// Timestamps keep the form they had: ISO 8601 with as many digits of the second as the value has.
	[InlineData("TIMESTAMP '2026-03-04 05:06:07'", "\"2026-03-04T05:06:07\"")]
	[InlineData("TIMESTAMP '2026-03-04 05:06:07.123456'", "\"2026-03-04T05:06:07.123456\"")]
	[InlineData("TIMESTAMPTZ '2026-03-04 05:06:07.5+02'", "\"2026-03-04T03:06:07.5Z\"")]
	[InlineData("TIMETZ '05:06:07.5+02'", "\"0001-01-02T05:06:07.5+02:00\"")]
	[InlineData("TIMESTAMP 'infinity'", "\"9999-12-31T23:59:59.9999999\"")]
	[InlineData("TIMESTAMP '-infinity'", "\"0001-01-01T00:00:00\"")]
	[InlineData("TIMESTAMPTZ 'infinity'", "\"9999-12-31T23:59:59.9999999\"")]
	[InlineData("TIMESTAMPTZ '-infinity'", "\"0001-01-01T00:00:00\"")]
	// JSON has no number for these, so they are the text that Export writes.
	[InlineData("'NaN'::float8", "\"NaN\"")]
	[InlineData("'Infinity'::float8", "\"Infinity\"")]
	[InlineData("'-Infinity'::real", "\"-Infinity\"")]
	[InlineData("ARRAY['NaN'::real, 1.5]", "[\"NaN\",1.5]")]
	// The dates and times of a range are written year first.
	[InlineData("daterange('2026-03-04', '2026-03-06')", "\"[2026-03-04,2026-03-06)\"")]
	[InlineData("daterange(NULL, '2026-03-06')", "\"(,2026-03-06)\"")]
	[InlineData("tsrange('2026-03-04 05:06:07.5', '2026-03-05')", "\"[2026-03-04 05:06:07.5,2026-03-05 00:00:00)\"")]
	[InlineData("tstzrange('2026-03-04 05:06:07+02', '2026-03-05 00:00:00+00')", "\"[2026-03-04 03:06:07Z,2026-03-05 00:00:00Z)\"")]
	[InlineData("ARRAY[daterange('2026-03-04', '2026-03-06')]", "[\"[2026-03-04,2026-03-06)\"]")]
	public async Task QueryAndScalar_OfAValue_ReturnItsForm(string value, string expected)
	{
		DatabaseSteps steps = await CreateStepsAsync().ConfigureAwait(true);

		StepResponse<JsonArray> rows = await steps.ExecuteQueryV2Async($"SELECT {value} AS a", cancellationToken: Token).ConfigureAwait(true);
		StepResponse<JsonNode> scalar = await steps.ExecuteScalarV2Async($"SELECT {value}", cancellationToken: Token).ConfigureAwait(true);

		AssertSameJson(expected, rows.Data![0]!["a"]);
		AssertSameJson(expected, scalar.Data);
	}

	// Thai writes another year, German a comma in a number. A range has no form of its own here and gives the text of the provider.
	[Theory]
	[InlineData("th-TH")]
	[InlineData("de-DE")]
	public async Task QueryAndScalar_UnderAnyCulture_ReturnTheSameForms(string culture)
	{
		const string VALUES = """
			DATE '2026-03-04' AS day, TIME '05:06:07.5' AS at, INTERVAL '1 day 00:00:00.5' AS took, TIMESTAMP '2026-03-04 05:06:07.5' AS local,
			numrange(1.5, 2.5) AS span, ARRAY[numrange(-1.5, 2.5)] AS spans, daterange('2026-03-04', '2026-03-06') AS period, 1.5::float8 AS d
			""";
		DatabaseSteps steps = await CreateStepsAsync().ConfigureAwait(true);
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

		StepResponse<JsonArray> rows = await steps.ExecuteQueryV2Async($"SELECT {VALUES}", cancellationToken: Token).ConfigureAwait(true);
		StepResponse<JsonNode> scalar = await steps.ExecuteScalarV2Async("SELECT numrange(1.5, 2.5)", cancellationToken: Token).ConfigureAwait(true);

		AssertSameJson(
			"""[{"day":"2026-03-04","at":"05:06:07.5000000","took":"1.00:00:00.5000000","local":"2026-03-04T05:06:07.5","span":"[1.5,2.5)","spans":["[-1.5,2.5)"],"period":"[2026-03-04,2026-03-06)","d":1.5}]""",
			rows.Data);
		AssertSameJson("\"[1.5,2.5)\"", scalar.Data);
		Assert.Equal(culture, CultureInfo.CurrentCulture.Name);
	}

	[Fact]
	public async Task QueryAndExport_OfTheSameValues_WriteTheSameForms()
	{
		const string VALUES = """
			DATE '2026-03-04' AS day, TIME '05:06:07.5' AS at, INTERVAL '-400 days -00:00:00.000001' AS took, B'0101'::bit(4) AS bits,
			B'1'::varbit AS vary, 'a=>1, b=>NULL'::hstore AS map, ARRAY[DATE 'infinity', NULL] AS days, ARRAY[TIME '05:06'] AS times,
			ARRAY[INTERVAL '3 days'] AS spans, ARRAY[B'10'::varbit] AS strings, ARRAY['a=>1'::hstore] AS maps, numrange(1.5, 2.5) AS span,
			daterange('2026-03-04', '2026-03-06') AS period, tstzrange('2026-03-04 05:06:07+02', NULL) AS since, 'NaN'::float8 AS nan,
			ARRAY['-Infinity'::real] AS lows
			""";
		DatabaseSteps steps = await CreateStepsAsync().ConfigureAwait(true);
		string path = _folder.File("out");

		StepResponse<JsonArray> rows = await steps.ExecuteQueryV2Async($"SELECT {VALUES}", cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteExportV1Async($"SELECT {VALUES}", null, CommandType.Text, DatabaseExportFormat.JsonLines, path, cancellationToken: Token)
			.ConfigureAwait(true);

		AssertSameJson(await File.ReadAllTextAsync(path, Token).ConfigureAwait(true), rows.Data![0]);
	}

	// Export writes seven digits of the second, Query only those the value has.
	[Theory]
	[InlineData("TIMESTAMP '2026-03-04 05:06:07.123456'")]
	[InlineData("TIMESTAMPTZ '2026-03-04 05:06:07+02'")]
	[InlineData("TIMETZ '05:06:07.5-03'")]
	[InlineData("TIMESTAMPTZ 'infinity'")]
	public async Task QueryAndExport_OfATimestamp_WriteTheSameInstant(string value)
	{
		DatabaseSteps steps = await CreateStepsAsync().ConfigureAwait(true);
		string path = _folder.File("out");

		StepResponse<JsonNode> scalar = await steps.ExecuteScalarV2Async($"SELECT {value}", cancellationToken: Token).ConfigureAwait(true);
		await steps.ExecuteExportV1Async($"SELECT {value} AS a", null, CommandType.Text, DatabaseExportFormat.JsonLines, path, cancellationToken: Token)
			.ConfigureAwait(true);

		string exported = JsonNode.Parse(await File.ReadAllTextAsync(path, Token).ConfigureAwait(true))!["a"]!.GetValue<string>();
		Assert.Equal(Read(exported), Read(JsonNode.Parse(scalar.Data!.ToJsonString())!.GetValue<string>()));

		static (DateTime, DateTimeKind) Read(string text)
		{
			DateTime read = DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
			return (read, read.Kind);
		}
	}

	private static void AssertSameJson(string expected, JsonNode? actual)
		=> Assert.True(
			JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual?.ToJsonString() ?? "null")),
			$"Expected {expected}, got {actual?.ToJsonString() ?? "null"}");

	// The extension is added over a connection of its own, so that the pool of the steps learns its types.
	private async Task<DatabaseSteps> CreateStepsAsync()
	{
		NpgsqlConnectionStringBuilder connectionString = new(_server.RequireConnectionString()) { Timezone = "UTC" };
		string settings = connectionString.ConnectionString + ";Array Nullability Mode=Always";
		connectionString.ApplicationName = "setup";
		NpgsqlConnection connection = new(connectionString.ConnectionString);
		await using (connection.ConfigureAwait(true))
		{
			await connection.OpenAsync(Token).ConfigureAwait(true);
			NpgsqlCommand create = new("CREATE EXTENSION IF NOT EXISTS hstore", connection);
			await using (create.ConfigureAwait(true))
			{
				await create.ExecuteNonQueryAsync(Token).ConfigureAwait(true);
			}
		}

		DatabaseOptions options = new() { ProviderName = _factory.Name, ConnectionString = settings, AllowedRoots = { _folder.Allowed } };
		return new DatabaseSteps(options, new RecordingLogger(), meterFactory: null);
	}
}
