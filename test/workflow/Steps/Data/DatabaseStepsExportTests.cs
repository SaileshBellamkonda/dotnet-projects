// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Workflow.Steps.Data.Internal;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// The <c>Database/Export</c> step against PostgreSQL, a provider with a sequential reader and many types. The expected text of each type is its invariant form,
/// so the tests run under a culture that writes numbers and dates in another way. The server is asked to report error details, so that its text holds values.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The SQL of these tests is built from their own constants.")]
public sealed class DatabaseStepsExportTests : IClassFixture<PostgreSqlServerFixture>, IDisposable
{
	private const string TYPES = """
		SELECT 1234567.5000::numeric(12,4) AS num, (-42)::bigint AS n, (-1.5)::float8 AS d, 'NaN'::float8 AS nan, '-Infinity'::float4 AS low, true AS yes,
			'11111111-2222-3333-4444-555555555555'::uuid AS id, DATE '2026-03-04' AS day, TIME '05:06:07.5' AS at, TIMESTAMP '2026-03-04 05:06:07' AS local,
			TIMESTAMPTZ '2026-03-04 05:06:07+02' AS instant, INTERVAL '-1 day -02:03:04' AS took, '\xfbef'::bytea AS bin, '{"a": 1}'::jsonb AS doc,
			ARRAY[1.50, 2]::numeric[] AS nums, ARRAY['a', '=b'] AS texts, NULL::text AS nothing, '10.0.0.1'::inet AS ip, numrange(1.5, 2.5) AS span,
			'-x'::char(3) AS fixed
		""";

	private const string HEADER = "num,n,d,nan,low,yes,id,day,at,local,instant,took,bin,doc,nums,texts,nothing,ip,span,fixed";

	private readonly PostgreSqlServerFixture _server;
	private readonly RecordingLogger _logger = new();
	private readonly ExportFolder _folder = new();
	private readonly WrappingProviderFactory _factory = new(NpgsqlFactory.Instance);

	public DatabaseStepsExportTests(PostgreSqlServerFixture server) => _server = server;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private string Target => _folder.File("out");

	public void Dispose()
	{
		_factory.Dispose();
		_folder.Dispose();
	}

	[Fact]
	public async Task Export_AsCsv_WritesEveryTypeTheSameUnderAnyCulture()
	{
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

		StepResponse<DatabaseExportResultV1> response = await ExportAsync(TYPES, DatabaseExportFormat.Csv).ConfigureAwait(true);

		Assert.Equal(1, response.Data!.RowCount);
		Assert.Equal(
			HEADER + "\r\n"
			+ "1234567.5000,-42,-1.5,NaN,-Infinity,true,11111111-2222-3333-4444-555555555555,2026-03-04,05:06:07.5000000,2026-03-04T05:06:07.0000000,"
			+ "2026-03-04T03:06:07.0000000Z,-1.02:03:04,++8=,\"{\"\"a\"\": 1}\",\"[1.50,2]\",\"[\"\"a\"\",\"\"=b\"\"]\",,10.0.0.1,\"[1.5,2.5)\",\"'-x \"\r\n",
			await ReadAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task Export_AsJsonLines_WritesEveryTypeTheSameUnderAnyCulture()
	{
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

		await ExportAsync(TYPES, DatabaseExportFormat.JsonLines).ConfigureAwait(true);

		Assert.Equal(
			"""
			{"num":1234567.5000,"n":-42,"d":-1.5,"nan":"NaN","low":"-Infinity","yes":true,"id":"11111111-2222-3333-4444-555555555555",
			"day":"2026-03-04","at":"05:06:07.5000000","local":"2026-03-04T05:06:07.0000000","instant":"2026-03-04T03:06:07.0000000Z",
			"took":"-1.02:03:04","bin":"++8=","doc":"{\"a\": 1}","nums":[1.50,2],"texts":["a","=b"],"nothing":null,"ip":"10.0.0.1",
			"span":"[1.5,2.5)","fixed":"-x "}
			""".ReplaceLineEndings(string.Empty) + "\n",
			await ReadAsync().ConfigureAwait(true));
	}

	// An enumeration has no text reader, so it is read as a value.
	[Fact]
	public async Task Export_OfOtherTextTypes_WritesThem()
	{
		await ExecuteAsync("DROP TYPE IF EXISTS mood; CREATE TYPE mood AS ENUM ('calm'); CREATE EXTENSION IF NOT EXISTS citext").ConfigureAwait(true);

		// A pool of its own, as Npgsql looks the types up when a pool opens its first connection
		await CreateSteps(static options => options.ConnectionString += ";Application Name=types")
			.ExecuteExportV1Async(
				"""SELECT 'calm'::mood AS e, 'Ab'::citext AS c, 'n'::name AS n, '[1]'::json AS j, '<a/>'::xml AS x, 'u' AS u, 'v'::varchar(5) AS v""",
				null, CommandType.Text, DatabaseExportFormat.Csv, Target, cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal("e,c,n,j,x,u,v\r\ncalm,Ab,n,[1],<a/>,u,v\r\n", await ReadAsync().ConfigureAwait(true));
	}

	// Arrays of more than one dimension, bit strings, a key and value type, arrays of dates and of binary values, and a type with a text of its own.
	[Fact]
	public async Task Export_OfNestedAndProviderTypes_WritesThemTheSameUnderAnyCulture()
	{
		await ExecuteAsync("CREATE EXTENSION IF NOT EXISTS hstore").ConfigureAwait(true);
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

		await CreateSteps(static options => options.ConnectionString += ";Application Name=nested")
			.ExecuteExportV1Async(
				"""
				SELECT ARRAY[[1,2],[3,4]] AS grid, B'1010'::bit(4) AS bits, 'a=>1, b=>NULL'::hstore AS map, ARRAY[DATE '2026-03-04'] AS days,
					ARRAY['\x01'::bytea] AS blobs, point(1.5, 2) AS spot
				""",
				null, CommandType.Text, DatabaseExportFormat.JsonLines, Target, cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal(
			"""
			{"grid":[[1,2],[3,4]],"bits":"1010","map":{"a":"1","b":null},"days":["2026-03-04"],"blobs":["AQ=="],"spot":"(1.5,2)"}
			""" + "\n",
			await ReadAsync().ConfigureAwait(true));
	}

	// Lower bounds other than 1 are part of a PostgreSQL array, and JSON has no place for them.
	[Fact]
	public async Task Export_OfAnArrayWithOtherLowerBounds_WritesAJsonArray()
	{
		await ExportAsync("SELECT '[0:1]={1,2}'::int[] AS a, '[-1:0][5:6]={{1,2},{3,4}}'::int[] AS grid", DatabaseExportFormat.JsonLines).ConfigureAwait(true);

		Assert.Equal("""{"a":[1,2],"grid":[[1,2],[3,4]]}""" + "\n", await ReadAsync().ConfigureAwait(true));
	}

	// Npgsql reads a null out of an array when its connection string asks for that.
	[Fact]
	public async Task Export_OfAnArrayWithANull_WritesItWhereNpgsqlReadsOne()
	{
		await CreateSteps(static options => options.ConnectionString += ";Array Nullability Mode=Always")
			.ExecuteExportV1Async("SELECT ARRAY[1, NULL] AS a", null, CommandType.Text, DatabaseExportFormat.JsonLines, Target, cancellationToken: Token)
			.ConfigureAwait(true);

		Assert.Equal("""{"a":[1,null]}""" + "\n", await ReadAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task Export_OfAWideResult_WritesEveryColumn()
	{
		string columns = string.Join(", ", Enumerable.Range(0, 1_500).Select(static index => $"{index} AS c{index}"));

		await ExportAsync($"SELECT {columns}", DatabaseExportFormat.Csv).ConfigureAwait(true);

		string expected = string.Join(',', Enumerable.Range(0, 1_500).Select(static index => $"c{index}")) + "\r\n"
			+ string.Join(',', Enumerable.Range(0, 1_500).Select(static index => index.ToString(CultureInfo.InvariantCulture))) + "\r\n";
		Assert.Equal(expected, await ReadAsync().ConfigureAwait(true));
	}

	// Many rows, more than the buffers of the step and of the provider hold.
	[Fact]
	public async Task Export_OfManyRows_WritesThemAll()
	{
		StepResponse<DatabaseExportResultV1> response = await ExportAsync(
			"SELECT g, repeat('x', 100) AS pad FROM generate_series(1, 50000) g", DatabaseExportFormat.Csv).ConfigureAwait(true);

		Assert.Equal(50_000, response.Data!.RowCount);
		Assert.Equal(new FileInfo(Target).Length, response.Data.ByteCount);
	}

	// The server sends rows without end: the step cancels the command, as closing the reader would otherwise read them all.
	[Fact]
	public async Task Export_PastTheLimit_CancelsTheQueryAndLeavesNoFile()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
		limit.CancelAfter(TimeSpan.FromSeconds(60));

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps(static options => options.MaxExportBytes = 1_000)
			.ExecuteExportV1Async(
				"WITH RECURSIVE r(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM r) SELECT n, repeat('x', 100) FROM r", null, CommandType.Text, DatabaseExportFormat.Csv, Target,
				cancellationToken: limit.Token)).ConfigureAwait(true);

		Assert.Equal("Database/Export would write more than DatabaseOptions.MaxExportBytes (1000 bytes) and wrote no file.", thrown.Message);
		Assert.Empty(_folder.Written());
	}

	[Theory]
	[InlineData("repeat('x', 1048577)")]
	[InlineData("decode(repeat('00', 786433), 'hex')")]
	[InlineData("repeat('x', 100000000)")]
	[InlineData("decode(repeat('00', 100000000), 'hex')")]
	[InlineData("to_jsonb(repeat('x', 2000000))")]
	[InlineData("ARRAY[repeat('x', 2000000)]")]
	public async Task Export_OfAHugeValue_FailsAndLeavesNoFile(string value)
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => ExportAsync($"SELECT {value} AS a", DatabaseExportFormat.JsonLines)).ConfigureAwait(true);

		Assert.Equal("Row 1, column 1 holds a value of more than 1048576 characters as it is written, and Database/Export wrote no file.", thrown.Message);
		Assert.Empty(_folder.Written());
	}

	// The longest text and the longest binary value, read piece by piece. One character or byte more is too long.
	[Theory]
	[InlineData("repeat('x', 1048576)", 1_048_576)]
	[InlineData("decode(repeat('00', 786432), 'hex')", 1_048_576)]
	public async Task Export_OfAValueOfTheLongestLength_WritesIt(string value, int length)
	{
		StepResponse<DatabaseExportResultV1> response = await ExportAsync($"SELECT {value} AS a", DatabaseExportFormat.Csv).ConfigureAwait(true);

		Assert.Equal(length + "a\r\n\r\n".Length, response.Data!.ByteCount);
	}

	// The message of the server quotes the value that it cannot turn into a number, at row 500.
	[Fact]
	public async Task Export_WhenTheQueryFailsAtARow_LeavesNoFileAndRepeatsNothingOfTheServer()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => ExportAsync(
			"SELECT CASE WHEN g = 500 THEN ('secret-5c2a' || g)::int ELSE g END FROM generate_series(1, 1000) g", DatabaseExportFormat.Csv))
			.ConfigureAwait(true);

		Assert.Equal("Database/Export failed and wrote no file (PostgresException, SQLSTATE 22P02).", thrown.Message);
		Assert.Null(thrown.InnerException);
		Assert.DoesNotContain("5c2a", thrown.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("5c2a", Assert.Single(_logger.Entries), StringComparison.Ordinal);
		Assert.Empty(_folder.Written());
	}

	[Fact]
	public async Task Export_WhenALaterStatementFails_LeavesNoFile()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => ExportAsync("SELECT 1 AS a; SELECT 1 / 0", DatabaseExportFormat.Csv)).ConfigureAwait(true);

		Assert.Equal("Database/Export failed and wrote no file (PostgresException, SQLSTATE 22012).", thrown.Message);
		Assert.Empty(_folder.Written());
	}

	// PostgreSQL holds numbers and durations that .NET does not, and Npgsql reads no null out of an array unless it is told to. The failure names the place,
	// not the value.
	[Theory]
	[InlineData("123456789012345678901234567890123456789::numeric")]
	[InlineData("INTERVAL '7 months'")]
	[InlineData("ARRAY[1, NULL]")]
	public async Task Export_OfAValueDotNetCannotHold_FailsAndNamesItsPlace(string value)
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => ExportAsync($"SELECT 1 AS a, {value} AS b", DatabaseExportFormat.Csv)).ConfigureAwait(true);

		Assert.StartsWith("Row 1, column 2 holds a value that cannot be written (", thrown.Message, StringComparison.Ordinal);
		Assert.EndsWith("); cast it to text. Database/Export wrote no file.", thrown.Message, StringComparison.Ordinal);
		Assert.Null(thrown.InnerException);
		Assert.Empty(_folder.Written());
	}

	[Fact]
	public async Task Export_CanceledWhileItWaitsForRows_ThrowsOperationCanceledAndLeavesNoFile()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
		limit.CancelAfter(TimeSpan.FromSeconds(1));

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateSteps().ExecuteExportV1Async(
			"SELECT pg_sleep(60)::text", null, CommandType.Text, DatabaseExportFormat.Csv, Target, cancellationToken: limit.Token)).ConfigureAwait(true);

		Assert.IsNotType<StepFailureException>(thrown);
		Assert.Empty(_folder.Written());
	}

	private Task<StepResponse<DatabaseExportResultV1>> ExportAsync(string command, DatabaseExportFormat format)
		=> CreateSteps().ExecuteExportV1Async(command, null, CommandType.Text, format, Target, cancellationToken: Token);

	private Task<string> ReadAsync() => File.ReadAllTextAsync(Target, Encoding.UTF8, Token);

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

	private DatabaseSteps CreateSteps(Action<DatabaseOptions>? configure = null)
	{
		NpgsqlConnectionStringBuilder connectionString = new(_server.RequireConnectionString()) { IncludeErrorDetail = true, Timezone = "UTC" };
		DatabaseOptions options = new() { ProviderName = _factory.Name, ConnectionString = connectionString.ConnectionString, AllowedRoots = { _folder.Allowed } };
		configure?.Invoke(options);
		return new DatabaseSteps(options, _logger, meterFactory: null);
	}
}
