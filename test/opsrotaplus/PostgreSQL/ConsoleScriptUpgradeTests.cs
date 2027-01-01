// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves that <c>opsrotaplus/00004-console.pgsql</c> upgrades a database at version 3, that without an override the
/// on-call candidates stay what they were, and that running it again changes nothing.
/// </summary>
/// <remarks>Each test builds a database of its own in the shared container, because the fixture's database already has every script.</remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own schema scripts, read from disk, and fixed literals; nothing is user input.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConsoleScriptUpgradeTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	// Two groups with shifts of two priorities, a deactivated user and shifts that start and end at the instants asked.
	private const string VERSION_3_ROWS = """
		INSERT INTO core.users (id, user_id, email, is_active)
		SELECT ('aaaaaaaa-0000-0000-0000-00000000000' || n)::UUID, 'u' || n, 'u' || n || '@example.com', n <> 4
		FROM generate_series(1, 5) AS n;
		INSERT INTO opsrotaplus.assignment_groups (id, group_id, group_name)
		VALUES ('11111111-1111-1111-1111-111111111111', 'one', 'One'), ('22222222-2222-2222-2222-222222222222', 'two', 'Two');
		INSERT INTO opsrotaplus.shift_roster (assignment_group_id, user_id, priority, start_time, end_time)
		SELECT g::UUID, ('aaaaaaaa-0000-0000-0000-00000000000' || u)::UUID, p, s::TIMESTAMPTZ, e::TIMESTAMPTZ
		FROM (VALUES
			('11111111-1111-1111-1111-111111111111', 1, 0, '2030-01-01 00:00Z', '2030-01-02 00:00Z'),
			('11111111-1111-1111-1111-111111111111', 2, 5, '2030-01-01 06:00Z', '2030-01-01 12:00Z'),
			('11111111-1111-1111-1111-111111111111', 3, 5, '2030-01-01 06:00Z', '2030-01-01 18:00Z'),
			('11111111-1111-1111-1111-111111111111', 4, 9, '2030-01-01 00:00Z', '2030-01-02 00:00Z'),
			('22222222-2222-2222-2222-222222222222', 5, 0, '2030-01-01 12:00Z', '2030-01-02 00:00Z')
		) AS shifts (g, u, p, s, e);
		""";

	// Every candidate of every group at instants before, at and after the shift boundaries.
	private const string CANDIDATES = """
		SELECT string_agg(g.group_id || ' ' || t.at::TEXT || ' ' || c.user_id::TEXT, E'\n' ORDER BY g.group_id, t.at, c.user_id)
		FROM opsrotaplus.assignment_groups AS g
		CROSS JOIN generate_series('2029-12-31 18:00Z'::TIMESTAMPTZ, '2030-01-02 06:00Z', INTERVAL '6 hours') AS t (at)
		CROSS JOIN LATERAL opsrotaplus.fn_on_call_candidates(g.id, t.at) AS c
		""";

	private const string FUNCTION = """
		SELECT concat_ws(' ', p.oid::REGPROCEDURE::TEXT, pg_get_function_result(p.oid), pg_get_userbyid(p.proowner), p.proacl::TEXT, p.proconfig::TEXT, p.provolatile::TEXT, p.prosecdef::TEXT)
		FROM pg_proc AS p
		WHERE p.oid = 'opsrotaplus.fn_on_call_candidates(uuid, timestamptz)'::REGPROCEDURE
		""";

	private const string SHAPE = """
		SELECT string_agg(line, E'\n' ORDER BY line)
		FROM (
			SELECT 'routine ' || p.oid::REGPROCEDURE::TEXT || ' ' || pg_get_userbyid(p.proowner) || ' ' || COALESCE(p.proacl::TEXT, '') || ' ' || md5(p.prosrc) AS line
			FROM pg_proc p WHERE p.pronamespace = 'opsrotaplus'::REGNAMESPACE
			UNION ALL
			SELECT 'relation ' || c.relkind::TEXT || ' ' || c.relname || ' ' || pg_get_userbyid(c.relowner)
			FROM pg_class c WHERE c.relnamespace = 'opsrotaplus'::REGNAMESPACE
			UNION ALL
			SELECT 'index ' || indexdef FROM pg_indexes WHERE schemaname = 'opsrotaplus'
			UNION ALL
			SELECT 'column ' || table_name || '.' || column_name || ' ' || data_type || ' ' || is_nullable || ' ' || COALESCE(column_default, '')
			FROM information_schema.columns WHERE table_schema = 'opsrotaplus'
			UNION ALL
			SELECT 'constraint ' || c.conname || ' ' || pg_get_constraintdef(c.oid) || ' ' || c.convalidated::TEXT
			FROM pg_constraint c WHERE c.connamespace = 'opsrotaplus'::REGNAMESPACE
			UNION ALL
			SELECT 'trigger ' || t.tgname || ' ' || t.tgrelid::REGCLASS::TEXT
			FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid
			WHERE c.relnamespace = 'opsrotaplus'::REGNAMESPACE AND NOT t.tgisinternal
			UNION ALL
			SELECT 'history ' || schema_name || ' ' || version::TEXT || ' ' || script FROM core.schema_versions
		) AS shape
		""";

	[Fact]
	public async Task ConsoleScript_OnAVersion3Database_LeavesTheCandidatesAsTheyWere()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await VersionAsync(3, cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await SchemaScripts.RunAsync(database.DataSource, VERSION_3_ROWS, cancellationToken).ConfigureAwait(true);
			await SchemaScripts.RunAsync(database.DataSource, "GRANT EXECUTE ON FUNCTION opsrotaplus.fn_on_call_candidates(UUID, TIMESTAMPTZ) TO goldbull_owner", cancellationToken).ConfigureAwait(true);
			object? candidates = await ScalarAsync(database, CANDIDATES, cancellationToken).ConfigureAwait(true);
			object? function = await ScalarAsync(database, FUNCTION, cancellationToken).ConfigureAwait(true);

			await RunScriptAsync(database, 4, cancellationToken).ConfigureAwait(true);

			Assert.NotNull(candidates);
			Assert.Equal(candidates, await ScalarAsync(database, CANDIDATES, cancellationToken).ConfigureAwait(true));
			Assert.Equal(function, await ScalarAsync(database, FUNCTION, cancellationToken).ConfigureAwait(true));
			Assert.Equal(4, await ScalarAsync(database, "SELECT opsrotaplus.get_version()", cancellationToken).ConfigureAwait(true));
			Assert.Equal("calendar_feeds goldbull_owner,overrides goldbull_owner", await ScalarAsync(database, "SELECT string_agg(tablename || ' ' || tableowner, ',' ORDER BY tablename) FROM pg_tables WHERE schemaname = 'opsrotaplus' AND tablename IN ('overrides', 'calendar_feeds')", cancellationToken).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task ConsoleScript_AppliedASecondTime_ChangesNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await VersionAsync(3, cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await RunScriptAsync(database, 4, cancellationToken).ConfigureAwait(true);
			object? shape = await ScalarAsync(database, SHAPE, cancellationToken).ConfigureAwait(true);

			await RunScriptAsync(database, 4, cancellationToken).ConfigureAwait(true);

			Assert.Equal(shape, await ScalarAsync(database, SHAPE, cancellationToken).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task ConsoleScript_OnAVersion2Database_IsOutOfOrder()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await VersionAsync(2, cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
				() => RunScriptAsync(database, 4, cancellationToken)).ConfigureAwait(true);

			Assert.Equal("SV001", exception.SqlState);
		}
	}

	[Theory]
	[InlineData("assignment_group_id, user_id, start_time, end_time", "'00000000-0000-0000-0000-000000000000', '2030-01-01', '2030-01-02'", "chk_overrides_user_id")]
	[InlineData("assignment_group_id, user_id, start_time, end_time", "'aaaaaaaa-0000-0000-0000-000000000001', '2030-01-02', '2030-01-02'", "chk_overrides_time")]
	[InlineData("assignment_group_id, user_id, replaced_user_id, start_time, end_time", "'aaaaaaaa-0000-0000-0000-000000000001', 'aaaaaaaa-0000-0000-0000-000000000001', '2030-01-01', '2030-01-02'", "chk_overrides_replaced_user_id")]
	[InlineData("assignment_group_id, user_id, start_time, end_time, cancelled_at", "'aaaaaaaa-0000-0000-0000-000000000001', '2030-01-01', '2030-01-02', CURRENT_TIMESTAMP", "chk_overrides_cancelled")]
	public async Task ConsoleScript_RefusesAnOverrideThatMeansNothing(string columns, string values, string constraintName)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await VersionAsync(3, cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await SchemaScripts.RunAsync(database.DataSource, VERSION_3_ROWS, cancellationToken).ConfigureAwait(true);
			await RunScriptAsync(database, 4, cancellationToken).ConfigureAwait(true);
			string insert = $"INSERT INTO opsrotaplus.overrides ({columns}) VALUES ('11111111-1111-1111-1111-111111111111', {values})";

			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
				() => SchemaScripts.RunAsync(database.DataSource, insert, cancellationToken)).ConfigureAwait(true);

			Assert.Equal(constraintName, exception.ConstraintName);
		}
	}

	private async Task<ScratchDatabase> VersionAsync(int version, CancellationToken cancellationToken)
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, cancellationToken).ConfigureAwait(false);
		foreach ((int _, string path) in SchemaScripts.List("core"))
		{
			await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
		}

		for (int number = 1; number <= version; number++)
		{
			await RunScriptAsync(database, number, cancellationToken).ConfigureAwait(false);
		}

		return database;
	}

	private static async Task RunScriptAsync(ScratchDatabase database, int number, CancellationToken cancellationToken)
	{
		string path = Assert.Single(SchemaScripts.List("opsrotaplus"), script => script.Number == number).Path;
		await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
	}

	private static async Task<object?> ScalarAsync(ScratchDatabase database, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = database.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
