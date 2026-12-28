// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using GoldBull.Workflow.Steps.Data.Internal;

using Microsoft.Data.Sqlite;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// The <c>Database/Export</c> step against SQLite in memory, which needs no server. The expected files are written out byte for byte: CSV after RFC 4180 with the
/// apostrophe before a formula, JSON lines with one object on each line.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The SQL of these tests is built from their own constants.")]
public sealed class DatabaseStepsExportSqliteTests : IDisposable
{
	private const int MAX_VALUE = 1_048_576;

	private readonly string _connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
	private readonly WrappingProviderFactory _factory = new(SqliteFactory.Instance);
	private readonly RecordingLogger _logger = new();
	private readonly ExportFolder _folder = new();
	private readonly SqliteConnection _keeper;

	// The database lives as long as one connection to it is open.
	public DatabaseStepsExportSqliteTests()
	{
		_keeper = new SqliteConnection(_connectionString);
		_keeper.Open();
	}

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private const string ROWS = """
		SELECT '=1+1' AS "=name", -5 AS n, -0.25 AS x, NULL AS gap, X'FBEF' AS bin
		UNION ALL SELECT 'say "a,b"', 9223372036854775807, 1.5, '', X''
		UNION ALL SELECT 'Zoë' || char(10) || '-2', 0, 2.0, '@at', X'00'
		""";

	public void Dispose()
	{
		_keeper.Dispose();
		_factory.Dispose();
		_folder.Dispose();
	}

	// Text of the data that starts like a formula gets the apostrophe; numbers and Base64, which the step formats itself, keep their first character. The
	// columns are computed and several, which the stream and text readers of Microsoft.Data.Sqlite do not survive.
	[Fact]
	public async Task Export_AsCsv_WritesAHeaderAndEveryRowWithFormulaEscaping()
	{
		StepResponse<DatabaseExportResultV1> response = await ExportAsync(ROWS, DatabaseExportFormat.Csv).ConfigureAwait(true);

		Assert.Equal(StepCode.Success, response.Code);
		await AssertFileAsync(
			response.Data!,
			rows: 3,
			"'=name,n,x,gap,bin\r\n"
			+ "'=1+1,-5,-0.25,,++8=\r\n"
			+ "\"say \"\"a,b\"\"\",9223372036854775807,1.5,,\r\n"
			+ "\"Zoë\n-2\",0,2,'@at,AA==\r\n").ConfigureAwait(true);
	}

	// A null and an empty text stay apart, and nothing is escaped for a spreadsheet.
	[Fact]
	public async Task Export_AsJsonLines_WritesOneObjectForEachRow()
	{
		StepResponse<DatabaseExportResultV1> response = await ExportAsync(ROWS, DatabaseExportFormat.JsonLines).ConfigureAwait(true);

		await AssertFileAsync(
			response.Data!,
			rows: 3,
			"""{"=name":"=1+1","n":-5,"x":-0.25,"gap":null,"bin":"++8="}""" + "\n"
			+ """{"=name":"say \"a,b\"","n":9223372036854775807,"x":1.5,"gap":"","bin":""}""" + "\n"
			+ """{"=name":"Zoë\n-2","n":0,"x":2,"gap":"@at","bin":"AA=="}""" + "\n").ConfigureAwait(true);
	}

	[Theory]
	[InlineData(DatabaseExportFormat.Csv, "a,b\r\n")]
	[InlineData(DatabaseExportFormat.JsonLines, "")]
	public async Task Export_OfNoRows_WritesTheHeaderOfCsvOnly(DatabaseExportFormat format, string content)
	{
		StepResponse<DatabaseExportResultV1> response = await ExportAsync("SELECT 1 AS a, 2 AS b WHERE 0", format).ConfigureAwait(true);

		await AssertFileAsync(response.Data!, rows: 0, content).ConfigureAwait(true);
	}

	[Fact]
	public async Task Export_UnderACultureWithADecimalComma_WritesAPeriod()
	{
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

		StepResponse<DatabaseExportResultV1> response = await ExportAsync("SELECT 1234.5 AS x", DatabaseExportFormat.Csv).ConfigureAwait(true);

		await AssertFileAsync(response.Data!, rows: 1, "x\r\n1234.5\r\n").ConfigureAwait(true);
	}

	// A dispatched step gets its parameters back from JSON, and they are never part of the command text.
	[Fact]
	public async Task Export_WithParameters_BindsThem()
	{
		const string HOSTILE = "x'); DROP TABLE t; --";
		Dictionary<string, object?> parameters = JsonSerializer.Deserialize<Dictionary<string, object?>>(
			JsonSerializer.Serialize(new Dictionary<string, object?> { ["text"] = HOSTILE, ["number"] = 7, ["none"] = null }))!;

		StepResponse<DatabaseExportResultV1> response = await CreateSteps().ExecuteExportV1Async(
			"SELECT @text AS text, @number AS number, @none AS none", parameters, CommandType.Text, DatabaseExportFormat.Csv, Target, cancellationToken: Token)
			.ConfigureAwait(true);

		await AssertFileAsync(response.Data!, rows: 1, $"text,number,none\r\n{HOSTILE},7,\r\n".Replace(HOSTILE, $"\"{HOSTILE}\"", StringComparison.Ordinal))
			.ConfigureAwait(true);
	}

	// The header is 3 bytes and each row 3 bytes.
	[Theory]
	[InlineData(9L)]
	[InlineData(null)]
	public async Task Export_UpToTheLimit_Succeeds(long? limit)
	{
		StepResponse<DatabaseExportResultV1> response = await ExportAsync(
			"SELECT 1 AS a UNION ALL SELECT 2", DatabaseExportFormat.Csv, options => options.MaxExportBytes = limit).ConfigureAwait(true);

		Assert.Equal(9, response.Data!.ByteCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Export_PastTheLimit_LeavesNoFileAndNoChangedFile(bool replacing)
	{
		if (replacing)
		{
			await File.WriteAllTextAsync(Target, "kept", Token).ConfigureAwait(true);
		}

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => ExportAsync(
			"SELECT 1 AS a UNION ALL SELECT 2", DatabaseExportFormat.Csv, static options => options.MaxExportBytes = 8, overwrite: true)).ConfigureAwait(true);

		Assert.Equal("Database/Export would write more than DatabaseOptions.MaxExportBytes (8 bytes) and wrote no file.", thrown.Message);
		Assert.Equal(replacing ? ["out"] : [], _folder.Written());
		if (replacing)
		{
			Assert.Equal("kept", await File.ReadAllTextAsync(Target, Token).ConfigureAwait(true));
		}
	}

	// A result without end stops at the limit.
	[Theory]
	[InlineData(DatabaseExportFormat.Csv)]
	[InlineData(DatabaseExportFormat.JsonLines)]
	public async Task Export_OfAResultWithoutEnd_StopsAtTheLimit(DatabaseExportFormat format)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps(static options => options.MaxExportBytes = 100_000)
			.ExecuteExportV1Async(
				"WITH RECURSIVE r(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM r) SELECT n FROM r", null, CommandType.Text, format, Target,
				cancellationToken: limit.Token)).ConfigureAwait(true);

		Assert.Contains("MaxExportBytes", thrown.Message, StringComparison.Ordinal);
		Assert.Empty(_folder.Written());
	}

	// A text of the longest length, and a blob whose Base64 has it.
	[Theory]
	[InlineData("replace(hex(zeroblob(524288)), '0', 'a')", MAX_VALUE)]
	[InlineData("zeroblob(786432)", MAX_VALUE)]
	public async Task Export_OfAValueOfTheLongestLength_WritesIt(string value, int length)
	{
		StepResponse<DatabaseExportResultV1> response = await ExportAsync($"SELECT {value} AS a", DatabaseExportFormat.Csv).ConfigureAwait(true);

		Assert.Equal(length + "a\r\n\r\n".Length, response.Data!.ByteCount);
	}

	[Theory]
	[InlineData("replace(hex(zeroblob(524288)), '0', 'a') || 'a'")]
	[InlineData("zeroblob(786433)")]
	public async Task Export_OfALongerValue_FailsAndNamesItsPlace(string value)
	{
		foreach (DatabaseExportFormat format in Enum.GetValues<DatabaseExportFormat>())
		{
			StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
				() => ExportAsync($"SELECT 1 AS a, 2 AS b UNION ALL SELECT 3, {value}", format)).ConfigureAwait(true);

			Assert.Equal("Row 2, column 2 holds a value of more than 1048576 characters as it is written, and Database/Export wrote no file.", thrown.Message);
			Assert.Empty(_folder.Written());
		}
	}

	// The value has the longest length, and the apostrophe before it takes it past that.
	[Fact]
	public async Task Export_OfAValueThatEscapingMakesTooLong_Fails()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => ExportAsync("SELECT '=' || substr(replace(hex(zeroblob(524288)), '0', 'a'), 2) AS a", DatabaseExportFormat.Csv)).ConfigureAwait(true);

		Assert.Equal("Row 1 holds a value of more than 1048576 characters as it is written, and Database/Export wrote no file.", thrown.Message);
		Assert.Empty(_folder.Written());
	}

	[Theory]
	[InlineData(DatabaseExportFormat.Csv)]
	[InlineData(DatabaseExportFormat.JsonLines)]
	public async Task Export_OfARowThatIsTooLong_Fails(DatabaseExportFormat format)
	{
		const string VALUE = "replace(hex(zeroblob(500000)), '0', 'a')";

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => ExportAsync($"SELECT {VALUE} AS a, {VALUE} AS b, {VALUE} AS c, {VALUE} AS d, {VALUE} AS e", format)).ConfigureAwait(true);

		Assert.Equal("Row 1 is longer than 4194304 characters, and Database/Export wrote no file.", thrown.Message);
		Assert.Empty(_folder.Written());
	}

	// SQLite quotes the path it cannot read in its message, and the path here is a value of the second row.
	[Fact]
	public async Task Export_WhenTheQueryFailsAtARow_LeavesNoFileAndRepeatsNothingOfTheProvider()
	{
		const string COMMAND = "SELECT json_extract('{}', p) AS a FROM (SELECT '$' AS p UNION ALL SELECT 'secret-5c2a')";
		Assert.Contains("secret-5c2a", ProviderMessage(COMMAND), StringComparison.Ordinal);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => ExportAsync(COMMAND, DatabaseExportFormat.Csv)).ConfigureAwait(true);

		Assert.Equal("Database/Export failed and wrote no file (SqliteException).", thrown.Message);
		AssertHoldsNoValue(thrown, "5c2a");
		Assert.Empty(_folder.Written());
	}

	// The second statement runs after the rows of the first one are read.
	[Fact]
	public async Task Export_WhenALaterStatementFails_LeavesNoFile()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => ExportAsync("SELECT 1 AS a; SELECT json_extract('{}', 'secret-5c2a')", DatabaseExportFormat.Csv)).ConfigureAwait(true);

		Assert.Equal("Database/Export failed and wrote no file (SqliteException).", thrown.Message);
		Assert.Empty(_folder.Written());
	}

	[Fact]
	public async Task Export_OfSeveralResults_WritesTheFirst()
	{
		StepResponse<DatabaseExportResultV1> response = await ExportAsync("SELECT 1 AS a; SELECT 2 AS b", DatabaseExportFormat.Csv).ConfigureAwait(true);

		await AssertFileAsync(response.Data!, rows: 1, "a\r\n1\r\n").ConfigureAwait(true);
	}

	[Fact]
	public async Task Export_OfACommandWithoutColumns_Fails()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => ExportAsync("CREATE TABLE t (a)", DatabaseExportFormat.Csv)).ConfigureAwait(true);

		Assert.Equal("The command returned no columns, and Database/Export wrote no file.", thrown.Message);
		Assert.Empty(_folder.Written());
	}

	[Fact]
	public async Task Export_OfTwoColumnsOfOneName_FailsAsJsonLinesOnly()
	{
		const string COMMAND = "SELECT 1 AS a, 2 AS a";

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(
			() => ExportAsync(COMMAND, DatabaseExportFormat.JsonLines)).ConfigureAwait(true);
		StepResponse<DatabaseExportResultV1> csv = await ExportAsync(COMMAND, DatabaseExportFormat.Csv).ConfigureAwait(true);

		Assert.Equal("Column 2 has the name of an earlier column, which JSON lines cannot hold, and Database/Export wrote no file.", thrown.Message);
		await AssertFileAsync(csv.Data!, rows: 1, "a,a\r\n1,2\r\n").ConfigureAwait(true);
	}

	// A replaced file keeps its permissions: a private one stays private, and one that others may write does not lose that either.
	[Theory]
	[InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite)]
	[InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite)]
	public async Task Export_OntoAFile_KeepsItsPermissions(UnixFileMode mode)
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		await File.WriteAllTextAsync(Target, "old", Token).ConfigureAwait(true);
		File.SetUnixFileMode(Target, mode);

		await ExportAsync("SELECT 1 AS a", DatabaseExportFormat.Csv, overwrite: true).ConfigureAwait(true);

		Assert.Equal(mode, File.GetUnixFileMode(Target));
		Assert.Equal("a\r\n1\r\n", await File.ReadAllTextAsync(Target, Token).ConfigureAwait(true));
		Assert.Equal(["out"], _folder.Written());
	}

	// The permissions the file had when the step started still bound the result, also when it was removed while the query ran.
	[Fact]
	public async Task Export_OntoAFileThatGoesWhileTheStepRuns_IsNoWiderThanItWas()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		await File.WriteAllTextAsync(Target, "old", Token).ConfigureAwait(true);
		File.SetUnixFileMode(Target, UnixFileMode.UserRead | UnixFileMode.UserWrite);

		await ExportAsync("SELECT 1 AS a", DatabaseExportFormat.Csv, options => options.ConfigureDbCommand = _ => File.Delete(Target), overwrite: true)
			.ConfigureAwait(true);

		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Target));
	}

	[Fact]
	public async Task Export_OfANewFile_HasThePermissionsOfAnyNewFile()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		string other = Path.Join(_folder.Outside, "new");
		await File.WriteAllTextAsync(other, "", Token).ConfigureAwait(true);

		await ExportAsync("SELECT 1 AS a", DatabaseExportFormat.Csv).ConfigureAwait(true);

		Assert.Equal(File.GetUnixFileMode(other), File.GetUnixFileMode(Target));
	}

	// The command hook runs after the first check of the path and before the file is written.
	[Theory]
	[InlineData(true, "Database/Export may not use the local path (OutsideRoots).")]
	[InlineData(false, "Database/Export found that the local path changed while the step ran.")]
	public async Task Export_WhenTheFolderBecomesALinkWhileTheStepRuns_WritesNothingThere(bool outside, string message)
	{
		string folder = Directory.CreateDirectory(_folder.File("sub")).FullName;
		string elsewhere = outside ? _folder.Outside : Directory.CreateDirectory(_folder.File("other")).FullName;

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => CreateSteps(options => options.ConfigureDbCommand = _ =>
			{
				Directory.Delete(folder);
				Directory.CreateSymbolicLink(folder, elsewhere);
			})
			.ExecuteExportV1Async("SELECT 1 AS a", null, CommandType.Text, DatabaseExportFormat.Csv, Path.Join(folder, "out"), cancellationToken: Token))
			.ConfigureAwait(true);

		Assert.Equal(message, thrown.Message);
		Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));
	}

	[Fact]
	public async Task Export_WhenTheTargetBecomesAFolderWhileTheStepRuns_Fails()
	{
		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => ExportAsync(
			"SELECT 1 AS a", DatabaseExportFormat.Csv, options => options.ConfigureDbCommand = _ => Directory.CreateDirectory(Target), overwrite: true))
			.ConfigureAwait(true);

		Assert.Equal("Database/Export writes no file to a folder or a configured root.", thrown.Message);
		Assert.Equal(["out"], _folder.Written());
	}

	[Fact]
	public async Task Export_CanceledWhileItRuns_ThrowsOperationCanceledAndLeavesNoFile()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Token);

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateSteps(options => options.ConfigureDbCommand = _ => limit.Cancel())
			.ExecuteExportV1Async("SELECT 1 AS a", null, CommandType.Text, DatabaseExportFormat.Csv, Target, cancellationToken: limit.Token)).ConfigureAwait(true);

		Assert.IsNotType<StepFailureException>(thrown);
		Assert.Empty(_folder.Written());
	}

	private string Target => _folder.File("out");

	private Task<StepResponse<DatabaseExportResultV1>> ExportAsync(
		string command,
		DatabaseExportFormat format,
		Action<DatabaseOptions>? configure = null,
		bool overwrite = true)
		=> CreateSteps(configure).ExecuteExportV1Async(command, null, CommandType.Text, format, Target, overwrite, Token);

	// The file, its size and its digest, with no byte order mark and no temporary file beside it
	private async Task AssertFileAsync(DatabaseExportResultV1 result, long rows, string content)
	{
		byte[] bytes = await File.ReadAllBytesAsync(Target, Token).ConfigureAwait(true);
		Assert.Equal(content, Encoding.UTF8.GetString(bytes));
		Assert.Equal(Encoding.UTF8.GetBytes(content), bytes);
		Assert.Equal(new DatabaseExportResultV1(rows, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes))), result);
		Assert.Equal(["out"], _folder.Written());
	}

	private void AssertHoldsNoValue(StepFailureException thrown, string value)
	{
		Assert.Null(thrown.InnerException);
		Assert.DoesNotContain(value, thrown.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(value, Assert.Single(_logger.Entries), StringComparison.Ordinal);
	}

	private string ProviderMessage(string command)
	{
		using SqliteCommand direct = _keeper.CreateCommand();
		direct.CommandText = command;
		return Assert.Throws<SqliteException>(() =>
		{
			using SqliteDataReader reader = direct.ExecuteReader();
			while (reader.Read())
			{
			}
		}).Message;
	}

	private DatabaseSteps CreateSteps(Action<DatabaseOptions>? configure = null)
	{
		DatabaseOptions options = new() { ProviderName = _factory.Name, ConnectionString = _connectionString, AllowedRoots = { _folder.Allowed } };
		configure?.Invoke(options);
		return new DatabaseSteps(options, _logger, meterFactory: null);
	}
}
