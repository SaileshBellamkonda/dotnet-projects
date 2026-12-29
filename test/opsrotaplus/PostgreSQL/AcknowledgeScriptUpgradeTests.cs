// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves that <c>opsrotaplus/00003-acknowledge.pgsql</c> upgrades a database at version 2, keeps its rows, and changes
/// nothing when it runs again.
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
public sealed class AcknowledgeScriptUpgradeTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	// An open and a resolved alert of one dedup key, with history, as a database at version 2 holds them.
	private const string VERSION_2_ROWS = """
		INSERT INTO opsrotaplus.assignment_groups (id, group_id, group_name)
		VALUES ('11111111-1111-1111-1111-111111111111', 'upgrade', 'Upgrade');
		INSERT INTO opsrotaplus.alerts (id, assignment_group_id, dedup_key, severity, data)
		VALUES ('44444444-4444-4444-4444-444444444444', '11111111-1111-1111-1111-111111111111', 'k', 'high', '{"host": "a"}');
		INSERT INTO opsrotaplus.alerts (id, assignment_group_id, dedup_key, severity, status, resolved_at, resolved_by_name)
		VALUES ('55555555-5555-5555-5555-555555555555', '11111111-1111-1111-1111-111111111111', 'k', 'low', 'resolved', CURRENT_TIMESTAMP, 'before');
		INSERT INTO opsrotaplus.alert_events (alert_id, run_number, kind)
		VALUES ('44444444-4444-4444-4444-444444444444', 1, 'opened');
		""";

	private const string ROWS = """
		SELECT string_agg(line, E'\n' ORDER BY line)
		FROM (
			SELECT to_jsonb(a)::TEXT AS line FROM opsrotaplus.alerts AS a
			UNION ALL
			SELECT to_jsonb(e)::TEXT FROM opsrotaplus.alert_events AS e
			UNION ALL
			SELECT to_jsonb(g)::TEXT FROM opsrotaplus.assignment_groups AS g
		) AS rows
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
	public async Task AcknowledgeScript_OnAVersion2Database_KeepsTheRows()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await Version2Async(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			object? before = await ScalarAsync(database, ROWS, cancellationToken).ConfigureAwait(true);

			await RunScriptAsync(database, 3, cancellationToken).ConfigureAwait(true);

			Assert.Equal(before, await ScalarAsync(database, ROWS, cancellationToken).ConfigureAwait(true));
			Assert.Equal(3, await ScalarAsync(database, "SELECT opsrotaplus.get_version()", cancellationToken).ConfigureAwait(true));
			Assert.Equal("goldbull_owner", await ScalarAsync(database, "SELECT tableowner FROM pg_tables WHERE schemaname = 'opsrotaplus' AND tablename = 'ack_tokens'", cancellationToken).ConfigureAwait(true));
			foreach (string index in new[] { "idx_ack_tokens_alert", "idx_alerts_dedup_key_resolved", "idx_alerts_opened" })
			{
				Assert.Equal(true, await ScalarAsync(database, $"SELECT to_regclass('opsrotaplus.{index}') IS NOT NULL", cancellationToken).ConfigureAwait(true));
			}
		}
	}

	[Fact]
	public async Task AcknowledgeScript_AppliedASecondTime_ChangesNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await Version2Async(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await RunScriptAsync(database, 3, cancellationToken).ConfigureAwait(true);
			object? shape = await ScalarAsync(database, SHAPE, cancellationToken).ConfigureAwait(true);
			object? rows = await ScalarAsync(database, ROWS, cancellationToken).ConfigureAwait(true);

			await RunScriptAsync(database, 3, cancellationToken).ConfigureAwait(true);

			Assert.Equal(shape, await ScalarAsync(database, SHAPE, cancellationToken).ConfigureAwait(true));
			Assert.Equal(rows, await ScalarAsync(database, ROWS, cancellationToken).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task AcknowledgeScript_OnABaselineDatabase_IsOutOfOrder()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await BaselineAsync(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
				() => RunScriptAsync(database, 3, cancellationToken)).ConfigureAwait(true);

			Assert.Equal("SV001", exception.SqlState);
		}
	}

	[Theory]
	[InlineData(@"'\x00'::BYTEA, '22222222-2222-2222-2222-222222222222'", "chk_ack_tokens_token_hash")]
	[InlineData("sha256('t'), '00000000-0000-0000-0000-000000000000'", "chk_ack_tokens_user_id")]
	public async Task AcknowledgeScript_RefusesATokenWithoutAHashOrAUser(string values, string constraintName)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await Version2Async(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await RunScriptAsync(database, 3, cancellationToken).ConfigureAwait(true);
			string insert = "INSERT INTO opsrotaplus.ack_tokens (token_hash, user_id, alert_id, expires_at) " +
				$"VALUES ({values}, '44444444-4444-4444-4444-444444444444', CURRENT_TIMESTAMP)";

			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
				() => SchemaScripts.RunAsync(database.DataSource, insert, cancellationToken)).ConfigureAwait(true);

			Assert.Equal(constraintName, exception.ConstraintName);
		}
	}

	private async Task<ScratchDatabase> BaselineAsync(CancellationToken cancellationToken)
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, cancellationToken).ConfigureAwait(false);
		foreach ((int _, string path) in SchemaScripts.List("core"))
		{
			await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
		}

		await RunScriptAsync(database, 1, cancellationToken).ConfigureAwait(false);

		return database;
	}

	private async Task<ScratchDatabase> Version2Async(CancellationToken cancellationToken)
	{
		ScratchDatabase database = await BaselineAsync(cancellationToken).ConfigureAwait(false);
		await RunScriptAsync(database, 2, cancellationToken).ConfigureAwait(false);
		await SchemaScripts.RunAsync(database.DataSource, VERSION_2_ROWS, cancellationToken).ConfigureAwait(false);

		return database;
	}

	private static async Task RunScriptAsync(ScratchDatabase database, int number, CancellationToken cancellationToken)
	{
		string path = SchemaScripts.List("opsrotaplus").Single(script => script.Number == number).Path;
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
