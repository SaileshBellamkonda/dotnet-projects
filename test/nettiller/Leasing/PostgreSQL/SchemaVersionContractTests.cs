// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>What every schema owes its version history: the version, one row per script, and refusal out of order.</summary>
/// <param name="connectionString">Gives the container's superuser connection string, or skips the test without an engine.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test classes derive from it.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own scripts and fixed literals; nothing is user input.")]
public abstract class SchemaVersionContractTests(Func<string> connectionString)
{
	/// <summary>The SQLSTATE of a script run out of order.</summary>
	protected const string WRONG_ORDER = "SV001";

	/// <summary>The SQLSTATE of a dependency that is missing or too old.</summary>
	protected const string BAD_DEPENDENCY = "SV002";

	/// <summary>Gets the schema under test.</summary>
	/// <value>The folder and schema name.</value>
	protected abstract string Schema { get; }

	private int Highest => SchemaScripts.List(Schema)[^1].Number;

	[Fact]
	public async Task GetVersion_AfterEveryScript_IsTheHighestScriptNumber()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			Assert.Equal(Highest, await ReadVersionAsync(database, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task History_HoldsOneRowPerAppliedScript()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			IReadOnlyList<(int Version, string Script, string AppliedBy)> rows = await ReadHistoryAsync(database, ct).ConfigureAwait(true);
			IReadOnlyList<(int Number, string Path)> scripts = SchemaScripts.List(Schema);

			Assert.Equal(scripts.Select(static script => script.Number), rows.Select(static row => row.Version));
			Assert.All(scripts.Zip(rows), static pair => Assert.EndsWith(Path.GetFileName(pair.First.Path), pair.Second.Script, StringComparison.Ordinal));
			Assert.All(rows, static row => Assert.NotEmpty(row.AppliedBy));
		}
	}

	[Fact]
	public async Task GetVersion_IsAStableDefinerIntegerFunction_ThatPublicCannotExecute()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			string description = await ReadTextAsync(database, $"""
				SELECT format_type(p.prorettype, NULL) || ' ' || p.provolatile::TEXT || ' ' || p.prosecdef::TEXT || ' ' || has_function_privilege('public', p.oid, 'EXECUTE')::TEXT
				FROM pg_proc p
				WHERE p.oid = to_regprocedure('{Schema}.get_version()')
				""", ct).ConfigureAwait(true);

			Assert.Equal("integer s true false", description);
		}
	}

	[Fact]
	public async Task GetVersion_WithoutAHistoryRow_IsZero()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			Assert.Equal(Highest, await ReadVersionAsync(database, ct).ConfigureAwait(true));
			await SchemaScripts.RunAsync(database.DataSource, $"DELETE FROM core.schema_versions WHERE schema_name = '{Schema}'", ct).ConfigureAwait(true);

			Assert.Equal(0, await ReadVersionAsync(database, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task NewestScript_RunAgain_Succeeds_AndAddsNoRow()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			IReadOnlyList<(int Version, string Script, string AppliedBy)> before = await ReadHistoryAsync(database, ct).ConfigureAwait(true);

			await RunFileAsync(database, SchemaScripts.List(Schema)[^1].Path, ct).ConfigureAwait(true);

			Assert.Equal(before, await ReadHistoryAsync(database, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task NextScript_IsRecordedOnce_EvenWhenRunAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			int next = Highest + 1;

			await RunThrowawayAsync(database, next, ct).ConfigureAwait(true);
			await RunThrowawayAsync(database, next, ct).ConfigureAwait(true);

			Assert.Equal(next, await ReadVersionAsync(database, ct).ConfigureAwait(true));
			IReadOnlyList<(int Version, string Script, string AppliedBy)> rows = await ReadHistoryAsync(database, ct).ConfigureAwait(true);
			Assert.Single(rows, row => row.Version == next);
		}
	}

	[Fact]
	public async Task OlderScript_IsRefused_AndChangesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			string older = SchemaScripts.List(Schema)[^1].Path;
			await RunThrowawayAsync(database, Highest + 1, ct).ConfigureAwait(true);
			IReadOnlyList<(int Version, string Script, string AppliedBy)> before = await ReadHistoryAsync(database, ct).ConfigureAwait(true);

			PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => RunFileAsync(database, older, ct)).ConfigureAwait(true);

			Assert.Equal(WRONG_ORDER, refused.SqlState);
			Assert.Equal(before, await ReadHistoryAsync(database, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task SkippedNumber_IsRefused_AndChangesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			Assert.Equal(Highest, await ReadVersionAsync(database, ct).ConfigureAwait(true));
			int skipped = Highest + 2;
			IReadOnlyList<(int Version, string Script, string AppliedBy)> before = await ReadHistoryAsync(database, ct).ConfigureAwait(true);

			PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => RunThrowawayAsync(database, skipped, ct)).ConfigureAwait(true);

			Assert.Equal(WRONG_ORDER, refused.SqlState);
			Assert.Equal(before, await ReadHistoryAsync(database, ct).ConfigureAwait(true));
			Assert.Equal("false", await ReadTextAsync(database, $"SELECT (to_regclass('{Schema}.order_probe_{skipped}') IS NOT NULL)::TEXT", ct).ConfigureAwait(true));
		}
	}

	/// <summary>Creates a database of this test's own, with no schema at all.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the database.</returns>
	protected Task<ScratchDatabase> CreateEmptyAsync(CancellationToken cancellationToken)
		=> ScratchDatabase.CreateAsync(connectionString(), cancellationToken);

	/// <summary>Creates a database with every script of <c>core</c> and then of the schema under test.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the database.</returns>
	protected async Task<ScratchDatabase> CreateInstalledAsync(CancellationToken cancellationToken)
	{
		ScratchDatabase database = await CreateEmptyAsync(cancellationToken).ConfigureAwait(false);
		await InstallAsync(database, "core", cancellationToken).ConfigureAwait(false);
		if (Schema != "core")
		{
			await InstallAsync(database, Schema, cancellationToken).ConfigureAwait(false);
		}

		return database;
	}

	/// <summary>Runs every script of a schema, lowest number first.</summary>
	/// <param name="database">The database.</param>
	/// <param name="schema">The schema's folder name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the scripts have run.</returns>
	protected static async Task InstallAsync(ScratchDatabase database, string schema, CancellationToken cancellationToken)
	{
		foreach ((_, string path) in SchemaScripts.List(schema))
		{
			await RunFileAsync(database, path, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Runs one script file.</summary>
	/// <param name="database">The database.</param>
	/// <param name="path">The script.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the script has run.</returns>
	protected static async Task RunFileAsync(ScratchDatabase database, string path, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(database);

		string script = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
		await SchemaScripts.RunAsync(database.DataSource, script, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Runs the throwaway script of a number for the schema under test.</summary>
	/// <param name="database">The database.</param>
	/// <param name="number">The script's number.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="requiredCore">The lowest core version the script needs.</param>
	/// <returns>A task that completes when the script has run.</returns>
	protected Task RunThrowawayAsync(ScratchDatabase database, int number, CancellationToken cancellationToken, int requiredCore = 1)
	{
		ArgumentNullException.ThrowIfNull(database);

		string script = SchemaScripts.ReadNextScriptTemplate()
			.Replace("__SCHEMA__", Schema, StringComparison.Ordinal)
			.Replace("__VERSION__", number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
			.Replace("__SCRIPT__", $"{number:D5}-throwaway.pgsql", StringComparison.Ordinal)
			.Replace("__REQUIRED_CORE__", requiredCore.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

		return SchemaScripts.RunAsync(database.DataSource, script, cancellationToken);
	}

	/// <summary>Reads what <c>get_version()</c> of the schema under test reports.</summary>
	/// <param name="database">The database.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the version.</returns>
	protected async Task<int> ReadVersionAsync(ScratchDatabase database, CancellationToken cancellationToken)
		=> int.Parse(await ReadTextAsync(database, $"SELECT {Schema}.get_version()::TEXT", cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);

	/// <summary>Reads the history rows of the schema under test, lowest version first.</summary>
	/// <param name="database">The database.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the rows.</returns>
	protected async Task<IReadOnlyList<(int Version, string Script, string AppliedBy)>> ReadHistoryAsync(ScratchDatabase database, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(database);

		NpgsqlCommand command = database.DataSource.CreateCommand(
			$"SELECT version, script, applied_by::TEXT FROM core.schema_versions WHERE schema_name = '{Schema}' AND applied_at IS NOT NULL ORDER BY version");
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<(int Version, string Script, string AppliedBy)> rows = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					rows.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
				}

				return rows;
			}
		}
	}

	/// <summary>Reads the one text value a query returns.</summary>
	/// <param name="database">The database.</param>
	/// <param name="sql">The query.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the value, empty when there is no row.</returns>
	protected static async Task<string> ReadTextAsync(ScratchDatabase database, string sql, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(database);

		NpgsqlCommand command = database.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string ?? string.Empty;
		}
	}
}

