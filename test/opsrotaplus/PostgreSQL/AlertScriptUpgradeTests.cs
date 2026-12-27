// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves that <c>opsrotaplus/00002-alerts.pgsql</c> upgrades a database that holds only the baseline, keeps its rows,
/// and changes nothing when it runs again.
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
public sealed class AlertScriptUpgradeTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	// Rows the baseline accepts: a level for a user and a level that reassigns to the group itself.
	private const string BASELINE_ROWS = """
		INSERT INTO opsrotaplus.assignment_groups (id, group_id, group_name)
		VALUES ('11111111-1111-1111-1111-111111111111', 'upgrade', 'Upgrade');
		INSERT INTO opsrotaplus.escalation_matrix (assignment_group_id, level, action, target_user_id, notification_type)
		VALUES ('11111111-1111-1111-1111-111111111111', 1, 'notify', '22222222-2222-2222-2222-222222222222', 'email');
		INSERT INTO opsrotaplus.escalation_matrix (assignment_group_id, level, action, target_group_id)
		VALUES ('11111111-1111-1111-1111-111111111111', 2, 'reassign', '11111111-1111-1111-1111-111111111111');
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
	public async Task AlertScript_OnABaselineDatabase_KeepsTheRowsAsNotOnCall()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await BaselineAsync(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await RunAlertScriptAsync(database, cancellationToken).ConfigureAwait(true);

			Assert.Equal(2L, await ScalarAsync(database, "SELECT count(*) FROM opsrotaplus.escalation_matrix WHERE NOT target_on_call", cancellationToken).ConfigureAwait(true));
			Assert.Equal(2, await ScalarAsync(database, "SELECT opsrotaplus.get_version()", cancellationToken).ConfigureAwait(true));
			Assert.Equal(true, await ScalarAsync(database, "SELECT convalidated FROM pg_constraint WHERE conname = 'chk_escalation_target'", cancellationToken).ConfigureAwait(true));
			foreach (string table in new[] { "alerts", "alert_events", "notifications", "alert_automations", "sla_targets" })
			{
				Assert.Equal(true, await ScalarAsync(database, $"SELECT to_regclass('opsrotaplus.{table}') IS NOT NULL", cancellationToken).ConfigureAwait(true));
			}

			// A definer routine must not stay executable by PUBLIC.
			Assert.Equal(false, await ScalarAsync(
				database,
				"SELECT EXISTS (SELECT 1 FROM pg_proc p, aclexplode(COALESCE(p.proacl, acldefault('f', p.proowner))) a WHERE p.pronamespace = 'opsrotaplus'::REGNAMESPACE AND p.prosecdef AND a.grantee = 0)",
				cancellationToken).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task AlertScript_AppliedASecondTime_ChangesNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await BaselineAsync(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await RunAlertScriptAsync(database, cancellationToken).ConfigureAwait(true);
			object? before = await ScalarAsync(database, SHAPE, cancellationToken).ConfigureAwait(true);

			await RunAlertScriptAsync(database, cancellationToken).ConfigureAwait(true);
			object? after = await ScalarAsync(database, SHAPE, cancellationToken).ConfigureAwait(true);

			Assert.Equal(before, after);
		}
	}

	[Theory]
	[InlineData("NULL, NULL", "chk_notifications_recipient")]
	[InlineData("'22222222-2222-2222-2222-222222222222', '33333333-3333-3333-3333-333333333333'", "chk_notifications_recipient")]
	[InlineData("'00000000-0000-0000-0000-000000000000', NULL", "chk_notifications_user_id")]
	[InlineData("NULL, '00000000-0000-0000-0000-000000000000'", "chk_notifications_group_id")]
	[InlineData("NULL, '33333333-3333-3333-3333-333333333333'", "uq_notifications_key")]
	public async Task AlertScript_HoldsExactlyOneRecipientForANotification(string recipient, string constraintName)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await BaselineAsync(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await RunAlertScriptAsync(database, cancellationToken).ConfigureAwait(true);
			const string INSERT = "INSERT INTO opsrotaplus.notifications (alert_id, run_number, plan_number, repeat_number, level_number, purpose, channel, user_id, group_id) " +
				"VALUES ('44444444-4444-4444-4444-444444444444', 1, 1, 1, 1, 'page', 'slack', ";
			await SchemaScripts.RunAsync(
				database.DataSource,
				"INSERT INTO opsrotaplus.alerts (id, assignment_group_id, dedup_key, severity) VALUES ('44444444-4444-4444-4444-444444444444', '11111111-1111-1111-1111-111111111111', 'k', 'high');"
					+ INSERT + "NULL, '33333333-3333-3333-3333-333333333333')",
				cancellationToken).ConfigureAwait(true);

			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
				() => SchemaScripts.RunAsync(database.DataSource, INSERT + recipient + ")", cancellationToken)).ConfigureAwait(true);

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
		await SchemaScripts.RunAsync(database.DataSource, BASELINE_ROWS, cancellationToken).ConfigureAwait(false);

		return database;
	}

	private static Task RunAlertScriptAsync(ScratchDatabase database, CancellationToken cancellationToken)
		=> RunScriptAsync(database, 2, cancellationToken);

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
