// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The name filter script on a database upgraded from the version before it: every routine it changed answers a call made
/// with its previous argument list as it did before, the schema holds one signature per routine name and has no routine
/// left over from a signature that was replaced, the grants held on the replaced signatures moved to the new ones, and the
/// upgraded schema equals a fresh one in everything the privilege and standards tests look at.
/// </summary>
public sealed partial class PostgreSqlSchemaUpgradeTests
{
	private const string EXISTS_STATUS = """{"entityExists":true}""";

	private const string GONE_STATUS = """{"entityExists":false}""";

	/// <summary>The routines the script replaced or changed, whose previous argument lists must keep binding.</summary>
	private const string CHANGED_ROUTINES = "'fn_query_workflows', 'fn_count_workflows', 'fn_get_workflow_trend', 'fn_query_approvals', 'fn_query_entities', 'fn_count_entities', 'fn_list_entities_for_cleanup', 'sp_apply_entity_cleanup', 'sp_purge_instances', 'sp_create_api_key', 'fn_list_api_keys', 'fn_validate_api_key'";

	/// <summary>Statements that only read, each calling one changed routine with its previous argument list and returning text.</summary>
	private static readonly string[] _readingCalls =
	[
		$"SELECT instance_id || ' ' || run_status FROM workflow.fn_query_workflows('{HUB}', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, FALSE, FALSE, 100, NULL, NULL, NULL, FALSE, FALSE) ORDER BY 1",
		$"SELECT run_status || ' ' || status_count FROM workflow.fn_count_workflows('{HUB}', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, FALSE, FALSE, FALSE) ORDER BY 1",
		$"SELECT COALESCE(sum(item_count)::TEXT, '-') FROM workflow.fn_get_workflow_trend('{HUB}', CURRENT_TIMESTAMP - INTERVAL '1 hour', CURRENT_TIMESTAMP + INTERVAL '1 hour', INTERVAL '1 day', NULL, NULL, FALSE)",
		$"SELECT approval_id FROM workflow.fn_query_approvals('{HUB}', NULL, NULL, NULL, 100, NULL, NULL) ORDER BY 1",
		$"SELECT instance_id FROM workflow.fn_query_entities('{HUB}', NULL, FALSE, 100, NULL, NULL) ORDER BY 1",
		$"SELECT entity_count::TEXT FROM workflow.fn_count_entities('{HUB}', NULL, NULL)",
		$"SELECT instance_id || ' ' || category FROM workflow.fn_list_entities_for_cleanup('{HUB}', TRUE, TRUE, NULL, 100, NULL) ORDER BY 1",
		$"SELECT name || ' ' || scopes FROM workflow.fn_list_api_keys('{HUB}') ORDER BY 1",
		$"SELECT scopes FROM workflow.fn_validate_api_key('{HUB}', 'wfk_abcdefgh1234', ARRAY[1::SMALLINT], ARRAY[sha256('before')])",
	];

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryChangedRoutine_AnswersACallWithItsPreviousArgumentList_AsItDidBefore()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string role = "upgrade_" + Guid.NewGuid().ToString("N");
		ScratchDatabase database = await CreatePreviousVersionAsync(role, NameFiltersNumber, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await ExecuteAsync(
				database.DataSource,
				$"""
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
				VALUES ('{HUB}', '@counter@1', 'e1', CURRENT_TIMESTAMP, 'Running'), ('{HUB}', '@empty@1', 'e1', CURRENT_TIMESTAMP, 'Running'), ('{HUB}', 'purge-me', 'e1', CURRENT_TIMESTAMP, 'Completed');
				INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status)
				SELECT hub, instance_id, 'e1', current_execution_created_at, 'Name', run_status,
					CASE instance_id WHEN '@counter@1' THEN '{EXISTS_STATUS}' WHEN '@empty@1' THEN '{GONE_STATUS}' END
				FROM workflow.instances
				WHERE hub = '{HUB}' AND instance_id IN ('@counter@1', '@empty@1', 'purge-me');
				CALL workflow.sp_create_api_key('{HUB}', 'before', 'scope', 'abcdefgh1234', sha256('before'), 1::SMALLINT, NULL, NULL, NULL);
				""",
				ct).ConfigureAwait(true);

			List<string[]> before = [];
			foreach (string call in _readingCalls)
			{
				before.Add(await ReadStringsAsync(database, call, ct).ConfigureAwait(true));
			}

			Assert.Contains(before, static rows => rows.Length > 0);
			await ApplyScriptAsync(database, NameFiltersNumber, ct).ConfigureAwait(true);

			for (int index = 0; index < _readingCalls.Length; index++)
			{
				Assert.Equal(before[index], await ReadStringsAsync(database, _readingCalls[index], ct).ConfigureAwait(true));
			}

			// The writing calls, and the create call, by the previous argument lists, and what each did.
			await ExecuteAsync(database.DataSource, $"CALL workflow.sp_create_api_key('{HUB}', 'after', 'scope', 'zyxwvu987654', sha256('after'), 1::SMALLINT, NULL, NULL, NULL)", ct).ConfigureAwait(true);
			await ExecuteAsync(database.DataSource, $"CALL workflow.sp_apply_entity_cleanup('{HUB}', NULL, NULL, NULL, ARRAY['@empty@1', '@counter@1'])", ct).ConfigureAwait(true);
			await ExecuteAsync(database.DataSource, $"CALL workflow.sp_purge_instances('{HUB}', TIMESTAMPTZ '2000-01-01', NULL, NULL, NULL, ARRAY['purge-me'], NULL, 0)", ct).ConfigureAwait(true);

			Assert.Equal(["after {*}", "before {*}"], await ReadStringsAsync(database, $"SELECT name || ' ' || workflow_names::TEXT FROM workflow.fn_list_api_keys('{HUB}') ORDER BY 1", ct).ConfigureAwait(true));
			Assert.Equal(["@counter@1"], await ReadStringsAsync(database, $"SELECT instance_id FROM workflow.instances WHERE hub = '{HUB}' AND instance_id IN ('@counter@1', '@empty@1', 'purge-me')", ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUpgradedDatabase_HoldsOneSignaturePerRoutineName_AndTheGrantsOfTheReplacedSignaturesMoved()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string role = "upgrade_" + Guid.NewGuid().ToString("N");
		ScratchDatabase database = await CreatePreviousVersionAsync(role, NameFiltersNumber, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			// A login holding EXECUTE with grant option on every routine that is going to change, as the old signature held it.
			await ExecuteAsync(
				database.DataSource,
				$"""
				DO $BODY$
				DECLARE
					v_routine REGPROCEDURE;
				BEGIN
					FOR v_routine IN SELECT p.oid::REGPROCEDURE FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname IN ({CHANGED_ROUTINES}) LOOP
						EXECUTE format('GRANT EXECUTE ON ROUTINE %s TO {role} WITH GRANT OPTION', v_routine);
					END LOOP;
				END;
				$BODY$;
				""",
				ct).ConfigureAwait(true);

			string[] grantsBefore = await ReadStringsAsync(database, GrantedRoutinesSql(role), ct).ConfigureAwait(true);
			Assert.Equal(12, grantsBefore.Length);

			await ApplyScriptAsync(database, NameFiltersNumber, ct).ConfigureAwait(true);

			// Each new signature holds what the old one held, and the new validation routine takes the grants of the released one.
			string[] expectedGrants = [.. grantsBefore, "fn_validate_api_key_grant EXECUTE true"];
			string[] grantsAfter = await ReadStringsAsync(database, GrantedRoutinesSql(role), ct).ConfigureAwait(true);
			string[] sortedExpected = [.. expectedGrants.Order(StringComparer.Ordinal)];
			string[] sortedActual = [.. grantsAfter.Order(StringComparer.Ordinal)];
			Assert.Equal(sortedExpected, sortedActual);
			Assert.Empty(await ReadStringsAsync(database, OverloadedNamesSql, ct).ConfigureAwait(true));

			// A fresh database has the same: this guards the test itself, so that an overload the baseline owns on purpose shows here.
			ScratchDatabase fresh = await CreateFreshAsync(ct).ConfigureAwait(true);
			await using (fresh.ConfigureAwait(true))
			{
				Assert.Empty(await ReadStringsAsync(fresh, OverloadedNamesSql, ct).ConfigureAwait(true));
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUpgradedDatabase_PassesThePrivilegeChecks_AndEqualsAFreshOneInWhatTheStandardsTestsLookAt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase upgraded = await CreatePreviousVersionAsync("upgrade_" + Guid.NewGuid().ToString("N"), NameFiltersNumber, ct).ConfigureAwait(true);
		await using (upgraded.ConfigureAwait(true))
		{
			await ApplyScriptsFromAsync(upgraded, NameFiltersNumber, ct).ConfigureAwait(true);
			ScratchDatabase fresh = await CreateFreshAsync(ct).ConfigureAwait(true);
			await using (fresh.ConfigureAwait(true))
			{
				// The privilege checks: no SECURITY DEFINER routine is open to PUBLIC, and everything is owned by the owner role.
				string[] definer = await ReadStringsAsync(upgraded, "SELECT count(*)::TEXT FROM pg_proc AS p WHERE p.pronamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) AND p.prosecdef", ct).ConfigureAwait(true);
				Assert.NotEqual("0", Assert.Single(definer));
				Assert.Empty(await ReadStringsAsync(upgraded, OpenToPublicSql, ct).ConfigureAwait(true));
				Assert.Empty(await ReadStringsAsync(upgraded, ForeignOwnerSql, ct).ConfigureAwait(true));

				// The standards checks: tables, triggers, comments, constraints, indexes and the routine settings are the fresh ones.
				foreach ((string name, string sql) in _shapeQueries)
				{
					string[] expected = await ReadStringsAsync(fresh, sql, ct).ConfigureAwait(true);
					Assert.True(expected.Length > 0, $"The {name} query must return rows, or this comparison proves nothing.");
					string[] actual = await ReadStringsAsync(upgraded, sql, ct).ConfigureAwait(true);
					Assert.True(expected.AsEnumerable().SequenceEqual(actual, StringComparer.Ordinal), $"The upgraded schema differs from a fresh one in its {name}.");
				}

				Assert.Equal(
					["fn_count_workflows", "fn_get_workflow_trend", "fn_query_workflows"],
					await ReadStringsAsync(upgraded, "SELECT p.proname FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname IN ('fn_query_workflows', 'fn_count_workflows', 'fn_get_workflow_trend') AND 'plan_cache_mode=force_custom_plan' = ANY(p.proconfig) ORDER BY 1", ct).ConfigureAwait(true));
			}
		}
	}

	private static int NameFiltersNumber => SchemaScripts.List("workflow").Single(static script => script.Path.EndsWith(NAME_FILTERS_SLUG, StringComparison.Ordinal)).Number;

	private static string OverloadedNamesSql => "SELECT p.proname FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE GROUP BY p.proname HAVING count(*) > 1 ORDER BY 1";

	private static string OpenToPublicSql => "SELECT p.oid::REGPROCEDURE::TEXT FROM pg_proc AS p WHERE p.pronamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) AND p.prosecdef AND (p.proacl IS NULL OR EXISTS (SELECT 1 FROM aclexplode(p.proacl) AS a WHERE a.grantee = 0 AND a.privilege_type = 'EXECUTE')) ORDER BY 1";

	private static string ForeignOwnerSql => """
		SELECT 'routine ' || p.oid::REGPROCEDURE::TEXT FROM pg_proc AS p WHERE p.pronamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) AND pg_get_userbyid(p.proowner) <> 'goldbull_owner'
		UNION ALL
		SELECT 'table ' || c.oid::REGCLASS::TEXT FROM pg_class AS c WHERE c.relnamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) AND c.relkind IN ('r', 'p', 'S', 'v', 'm') AND NOT c.relispartition AND pg_get_userbyid(c.relowner) <> 'goldbull_owner'
		ORDER BY 1
		""";

	private static readonly (string Name, string Sql)[] _shapeQueries =
	[
		("routines", "SELECT p.proname || '(' || pg_get_function_identity_arguments(p.oid) || ') ' || COALESCE(pg_get_function_result(p.oid), '') || ' ' || p.prokind::TEXT || p.provolatile::TEXT || p.prosecdef::TEXT || ' ' || COALESCE(array_to_string(p.proconfig, ','), '') || ' ' || pg_get_userbyid(p.proowner) || ' ' || md5(p.prosrc) || ' ' || COALESCE(obj_description(p.oid, 'pg_proc'), '-') FROM pg_proc AS p WHERE p.pronamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) ORDER BY 1"),
		("columns", "SELECT c.oid::REGCLASS::TEXT || ' ' || a.attnum || ' ' || a.attname || ' ' || format_type(a.atttypid, a.atttypmod) || ' ' || a.attnotnull::TEXT || ' ' || COALESCE(pg_get_expr(d.adbin, d.adrelid), '-') || ' ' || COALESCE(col_description(c.oid, a.attnum), '-') FROM pg_class AS c JOIN pg_attribute AS a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped LEFT JOIN pg_attrdef AS d ON d.adrelid = c.oid AND d.adnum = a.attnum WHERE c.relnamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) AND c.relkind IN ('r', 'p') AND NOT c.relispartition ORDER BY c.oid::REGCLASS::TEXT, a.attnum"),
		("tables", "SELECT c.oid::REGCLASS::TEXT || ' ' || COALESCE(obj_description(c.oid, 'pg_class'), '-') FROM pg_class AS c WHERE c.relnamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) AND c.relkind IN ('r', 'p') AND NOT c.relispartition ORDER BY 1"),
		("constraints", "SELECT k.conrelid::REGCLASS::TEXT || ' ' || k.conname || ' ' || pg_get_constraintdef(k.oid) || ' ' || k.convalidated::TEXT || ' ' || COALESCE(obj_description(k.oid, 'pg_constraint'), '-') FROM pg_constraint AS k JOIN pg_class AS c ON c.oid = k.conrelid WHERE c.relnamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) AND NOT c.relispartition ORDER BY 1"),
		("indexes", "SELECT x.indrelid::REGCLASS::TEXT || ' ' || pg_get_indexdef(x.indexrelid) FROM pg_index AS x JOIN pg_class AS c ON c.oid = x.indrelid JOIN pg_class AS i ON i.oid = x.indexrelid WHERE c.relnamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) AND NOT c.relispartition AND NOT i.relispartition ORDER BY 1"),
		("triggers", "SELECT t.tgrelid::REGCLASS::TEXT || ' ' || t.tgname || ' ' || pg_get_triggerdef(t.oid) FROM pg_trigger AS t JOIN pg_class AS c ON c.oid = t.tgrelid WHERE NOT t.tgisinternal AND c.relnamespace IN ('core'::REGNAMESPACE, 'workflow'::REGNAMESPACE) AND NOT c.relispartition ORDER BY 1"),
	];

	private static string GrantedRoutinesSql(string role) => $"SELECT p.proname || ' ' || a.privilege_type || ' ' || a.is_grantable::TEXT FROM pg_proc AS p CROSS JOIN LATERAL aclexplode(p.proacl) AS a JOIN pg_roles AS r ON r.oid = a.grantee WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND r.rolname = '{role}' AND p.proname IN ({CHANGED_ROUTINES}, 'fn_validate_api_key_grant') ORDER BY 1";

	/// <summary>Creates a database and runs every core and workflow script on it, in order.</summary>
	private async Task<ScratchDatabase> CreateFreshAsync(CancellationToken cancellationToken)
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, cancellationToken).ConfigureAwait(false);
		foreach ((_, string path) in SchemaScripts.List("core"))
		{
			await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
		}

		foreach ((_, string path) in SchemaScripts.List("workflow"))
		{
			await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
		}

		return database;
	}
}
