// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of a deployment against a real PostgreSQL server. The built-in scripts show that a whole deployment works; small
/// scripts in a folder show what the runner does around a script.
/// </summary>
/// <remarks>
/// The small scripts are not re-runnable on purpose, so running one twice fails the run.
/// </remarks>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a constant of the tests.")]
public sealed class DeploymentRunnerTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>, IDisposable
{
	private const string FIRST_SCRIPT = """
		CREATE SCHEMA demo;
		CREATE TABLE demo.history (version INTEGER NOT NULL);
		CREATE FUNCTION demo.get_version() RETURNS INTEGER LANGUAGE sql STABLE
			AS 'SELECT COALESCE(max(version), 0) FROM demo.history';
		INSERT INTO demo.history VALUES (1);
		""";

	private const string SECOND_SCRIPT = """
		CREATE TABLE demo.second (id INTEGER);
		INSERT INTO demo.history VALUES (2);
		""";

	private const string THIRD_SCRIPT = """
		CREATE TABLE demo.third (id INTEGER);
		INSERT INTO demo.history VALUES (3);
		""";

	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("goldbull-db-tests-");

	/// <inheritdoc />
	public void Dispose() => _folder.Delete(recursive: true);

	[Fact]
	public async Task ApplyAsync_EmptyDatabase_DeploysEverySchemaAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		EmbeddedScriptSource source = new();
		IReadOnlyList<DatabaseScript> scripts = ScriptCatalog.Load(source).Plan(new Dictionary<string, int>(), []).Scripts;
		DeploymentRunner runner = new(source, database);

		DeploymentResult result = await runner.ApplyAsync([], cancellationToken);

		Assert.Null(result.Failure);
		Assert.Equal(scripts, result.Applied);
		IReadOnlyList<SchemaStatus> status = await runner.GetStatusAsync([], cancellationToken);
		Assert.Equal(
			scripts.GroupBy(static script => script.Schema).Select(static schema => new SchemaStatus(schema.Key, schema.Count(), schema.Count())),
			status);

		// The core scripts default applied_by to core.get_actor(), which falls back to the application name.
		Assert.Equal(
			DeploymentRunner.APPLICATION_NAME,
			await ScalarAsync<string>(database, "SELECT string_agg(DISTINCT applied_by, ',') FROM core.schema_versions", cancellationToken));
	}

	[Fact]
	public async Task ApplyAsync_ConnectionStringWithItsOwnApplicationName_RecordsTheNameOfTheToolAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		NpgsqlConnectionStringBuilder builder = new(database) { ApplicationName = "someone-else" };
		DeploymentRunner runner = new(new EmbeddedScriptSource(), builder.ConnectionString);

		DeploymentResult result = await runner.ApplyAsync(["core"], cancellationToken);

		Assert.Null(result.Failure);
		Assert.Equal(
			DeploymentRunner.APPLICATION_NAME,
			await ScalarAsync<string>(database, "SELECT string_agg(DISTINCT applied_by, ',') FROM core.schema_versions", cancellationToken));
	}

	[Fact]
	public async Task ApplyAsync_SecondRun_AppliesNothingAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeploymentRunner runner = new(new EmbeddedScriptSource(), await server.CreateDatabaseAsync(cancellationToken));
		await runner.ApplyAsync([], cancellationToken);

		DeploymentResult result = await runner.ApplyAsync([], cancellationToken);

		Assert.Null(result.Failure);
		Assert.Empty(result.Applied);
	}

	[Fact]
	public async Task ApplyAsync_OneSchema_DeploysItAndItsDependenciesOnlyAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		DeploymentRunner runner = new(new EmbeddedScriptSource(), database);

		DeploymentResult result = await runner.ApplyAsync(["logging"], cancellationToken);

		Assert.Null(result.Failure);
		Assert.Equal(["core", "logging"], result.Applied.Select(static script => script.Schema).Distinct());
		Assert.Equal(
			"core,logging",
			await ScalarAsync<string>(
				database,
				"SELECT string_agg(nspname, ',' ORDER BY nspname) FROM pg_namespace WHERE nspname IN ('core', 'logging', 'nettiller', 'opsrotaplus', 'workflow')",
				cancellationToken));
	}

	[Fact]
	public async Task ApplyAsync_InstalledSchema_RunsOnlyTheScriptsAboveItsVersionAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		DeploymentRunner runner = Runner(database, FIRST_SCRIPT);
		await runner.ApplyAsync([], cancellationToken);
		runner = Runner(database, FIRST_SCRIPT, SECOND_SCRIPT, THIRD_SCRIPT);

		DeploymentResult result = await runner.ApplyAsync([], cancellationToken);

		Assert.Null(result.Failure);
		Assert.Equal([2, 3], result.Applied.Select(static script => script.Number));
		Assert.Equal(3, await ScalarAsync<int>(database, "SELECT demo.get_version()", cancellationToken));
	}

	[Fact]
	public async Task ApplyAsync_DatabaseNewerThanTheScripts_AppliesNothingAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		await Runner(database, FIRST_SCRIPT, SECOND_SCRIPT).ApplyAsync([], cancellationToken);
		DeploymentRunner older = Runner(database, FIRST_SCRIPT);

		DeploymentResult result = await older.ApplyAsync([], cancellationToken);

		Assert.Null(result.Failure);
		Assert.Empty(result.Applied);
		Assert.Equal([new SchemaStatus("demo", 2, 1)], await older.GetStatusAsync([], cancellationToken));
	}

	[Fact]
	public async Task ApplyAsync_FailingScript_RollsItBackAndStopsAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		DeploymentRunner runner = Runner(database, FIRST_SCRIPT, SECOND_SCRIPT + "\nSELECT 1 / 0;", THIRD_SCRIPT);

		DeploymentResult result = await runner.ApplyAsync([], cancellationToken);

		Assert.Equal([1], result.Applied.Select(static script => script.Number));
		Assert.NotNull(result.Failure);
		Assert.Equal("demo/00002-step.pgsql", result.Failure.Script.Path);
		Assert.Equal("22012", result.Failure.SqlState);
		Assert.Equal(1, await ScalarAsync<int>(database, "SELECT demo.get_version()", cancellationToken));
		Assert.True(await ScalarAsync<bool>(database, "SELECT to_regclass('demo.second') IS NULL AND to_regclass('demo.third') IS NULL", cancellationToken));
	}

	// SV001 and SV002 are the codes of the order and dependency guards of a script (docs/dev/sql.md, "Adding a Script").
	[Theory]
	[InlineData("SV001")]
	[InlineData("SV002")]
	public async Task ApplyAsync_GuardOfAScript_IsReportedWithTheScriptAsync(string sqlState)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		DeploymentRunner runner = Runner(database, FIRST_SCRIPT, $"DO $$ BEGIN RAISE EXCEPTION 'guard text' USING ERRCODE = '{sqlState}'; END $$;");

		DeploymentResult result = await runner.ApplyAsync([], cancellationToken);

		Assert.NotNull(result.Failure);
		Assert.Equal("demo/00002-step.pgsql", result.Failure.Script.Path);
		Assert.Equal(sqlState, result.Failure.SqlState);
		Assert.Contains("guard text", result.Failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ApplyAsync_TwoRunsAtOnce_RunEachScriptOnceAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);

		// The pause keeps the first run inside its script while the second one starts.
		DeploymentRunner runner = Runner(database, "SELECT pg_sleep(1);\n" + FIRST_SCRIPT, SECOND_SCRIPT);

		DeploymentResult[] results = await Task.WhenAll(runner.ApplyAsync([], cancellationToken), runner.ApplyAsync([], cancellationToken));

		Assert.All(results, static result => Assert.Null(result.Failure));
		Assert.Equal([0, 2], results.Select(static result => result.Applied.Count).Order());
	}

	[Fact]
	public async Task PlanAsync_PendingScripts_ListsThemAndChangesNothingAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		DeploymentRunner runner = Runner(database, FIRST_SCRIPT, SECOND_SCRIPT);

		IReadOnlyList<DatabaseScript> pending = (await runner.PlanAsync([], cancellationToken)).Scripts;

		Assert.Equal(["demo/00001-step.pgsql", "demo/00002-step.pgsql"], pending.Select(static script => script.Path));
		Assert.True(await ScalarAsync<bool>(database, "SELECT to_regnamespace('demo') IS NULL", cancellationToken));
	}

	// A schema without get_version() counts as version 0, as docs/guide/database-setup.md describes for the store checks.
	[Theory]
	[InlineData("SELECT 1")]
	[InlineData("CREATE SCHEMA demo")]
	public async Task GetStatusAsync_NoVersionFunction_IsVersionZeroAsync(string prepare)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		await ScalarAsync<object>(database, prepare, cancellationToken);

		IReadOnlyList<SchemaStatus> status = await Runner(database, FIRST_SCRIPT, SECOND_SCRIPT).GetStatusAsync([], cancellationToken);

		Assert.Equal([new SchemaStatus("demo", 0, 2)], status);
	}

	[Fact]
	public async Task ApplyAsync_FailingScript_DoesNotReportTheConnectionStringAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		string password = new NpgsqlConnectionStringBuilder(database).Password!;
		DeploymentRunner runner = Runner(database, "SELECT 1 / 0;");

		DeploymentResult result = await runner.ApplyAsync([], cancellationToken);

		string output = result.ToString() + result.Failure;
		Assert.DoesNotContain(database, output, StringComparison.Ordinal);
		Assert.DoesNotContain($"Password={password}", output, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task ApplyAsync_WrongPassword_DoesNotReportThePasswordAsync()
	{
		const string PASSWORD = "wrong-password-7c1f";
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlConnectionStringBuilder builder = new(await server.CreateDatabaseAsync(cancellationToken)) { Password = PASSWORD };
		DeploymentRunner runner = Runner(builder.ConnectionString, FIRST_SCRIPT);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => runner.ApplyAsync([], cancellationToken));

		Assert.Equal(PostgresErrorCodes.InvalidPassword, exception.SqlState);
		Assert.DoesNotContain(PASSWORD, exception.ToString(), StringComparison.Ordinal);
	}

	private static async Task<T> ScalarAsync<T>(string database, string sql, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(database);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				return (T)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
			}
		}
	}

	// A folder source with the one schema demo, whose scripts are the given texts in order.
	private DeploymentRunner Runner(string database, params string[] scripts)
	{
		Directory.CreateDirectory(Path.Combine(_folder.FullName, "demo"));
		File.WriteAllText(
			Path.Combine(_folder.FullName, "schemas.json"),
			"{" + string.Join(',', Enumerable.Range(1, scripts.Length).Select(static number => $"\"{DatabaseScript.IdOf("demo", number)}\":{{}}")) + "}");
		foreach (string file in Directory.GetFiles(Path.Combine(_folder.FullName, "demo")))
		{
			File.Delete(file);
		}

		for (int index = 0; index < scripts.Length; index++)
		{
			File.WriteAllText(Path.Combine(_folder.FullName, "demo", $"{index + 1:D5}-step.pgsql"), scripts[index]);
		}

		return new DeploymentRunner(new DirectoryScriptSource(_folder.FullName), database);
	}
}
