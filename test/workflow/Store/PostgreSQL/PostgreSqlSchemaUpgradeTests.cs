// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Store;

/// <summary>
/// A database at the schema version before the signals script takes that script, from the working tree and found by its
/// slug, with its data and grants, and again without harm; callers that use the old signatures keep working; and the store
/// refuses to start on the older schema and starts on the newer one. The earlier scripts are the ones of the repository,
/// applied in order, never copies of released ones.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; the role name is generated here.")]
public sealed class PostgreSqlSchemaUpgradeTests(PostgreSqlContainerFixture fixture)
{
	private static readonly string[] _schemas = ["core", "workflow"];

	private const string SCRIPT_SLUG = "-signals-after-commit.pgsql";

	private const string HUB = "upgrade-hub";

	private const string RESOLVE_CALL = "CALL workflow.sp_resolve_approval('upgrade-hub', 'approval', 'Approve', NULL, NULL, 'seeded', 'decision', NULL)";

	private const string PASSWORD = "upgrade";

	private const string ROUTINES = "'fn_claim_step', 'sp_checkpoint_workflow', 'sp_complete_step', 'sp_create_workflow', 'sp_send_messages', 'sp_abandon_step', 'sp_resolve_approval'";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheNewScript_OnADatabaseAtThePreviousVersion_KeepsDataGrantsAndOwnership_AndRunsAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string role = "upgrade_" + Guid.NewGuid().ToString("N");
		ScratchDatabase database = await CreatePreviousVersionAsync(role, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			string[] grantsBefore = await ReadStringsAsync(database, GrantsSql(role), ct).ConfigureAwait(true);
			string[] routinesBefore = await ReadStringsAsync(database, RoutinesSql, ct).ConfigureAwait(true);
			string[] dataBefore = await ReadStringsAsync(database, DataSql, ct).ConfigureAwait(true);
			Assert.Equal(7, grantsBefore.Length);
			Assert.Equal(["1"], await ReadStringsAsync(database, "SELECT workflow.get_version()::TEXT", ct).ConfigureAwait(true));

			await ApplyNewScriptAsync(database, ct).ConfigureAwait(true);
			await ApplyNewScriptAsync(database, ct).ConfigureAwait(true);

			Assert.Equal(["2"], await ReadStringsAsync(database, "SELECT workflow.get_version()::TEXT", ct).ConfigureAwait(true));
			Assert.Equal(
				["1 00001-baseline.pgsql", "2 00002" + SCRIPT_SLUG],
				await ReadStringsAsync(database, "SELECT version || ' ' || script FROM core.schema_versions WHERE schema_name = 'workflow' ORDER BY version", ct).ConfigureAwait(true));
			Assert.Equal(dataBefore, await ReadStringsAsync(database, DataSql, ct).ConfigureAwait(true));
			Assert.Equal(grantsBefore, await ReadStringsAsync(database, GrantsSql(role), ct).ConfigureAwait(true));
			Assert.Equal(routinesBefore, await ReadStringsAsync(database, RoutinesSql, ct).ConfigureAwait(true));
			Assert.All(routinesBefore, static routine => Assert.EndsWith(" goldbull_owner no-public", routine, StringComparison.Ordinal));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AfterTheNewScript_CallsMadeTheOldWay_StillWork_ForARoleThatHoldsTheGrants()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string role = "upgrade_" + Guid.NewGuid().ToString("N");
		ScratchDatabase database = await CreatePreviousVersionAsync(role, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await ApplyNewScriptAsync(database, ct).ConfigureAwait(true);
			NpgsqlDataSource app = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(database.DataSource.ConnectionString) { Username = role, Password = PASSWORD }.ConnectionString);
			await using (app.ConfigureAwait(true))
			{
				// Each statement names the arguments the previous signature had and no more.
				await ExecuteAsync(app, "CALL workflow.sp_create_workflow('upgrade-hub', 'old-way', 'execution', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, NULL)", ct).ConfigureAwait(true);
				Assert.Equal(["Accepted"], await ReadStringsAsync(app, RESOLVE_CALL, ct).ConfigureAwait(true));
				(Guid Message, Guid Token)[] claimed = await ClaimTwoAsync(app, ct).ConfigureAwait(true);
				await ExecuteAsync(app, $"CALL workflow.sp_complete_step('{HUB}', '{claimed[0].Message}', '{claimed[0].Token}', 'seeded', 'response')", ct).ConfigureAwait(true);
				await ExecuteAsync(app, $"CALL workflow.sp_abandon_step('{HUB}', '{claimed[1].Message}', '{claimed[1].Token}')", ct).ConfigureAwait(true);
				await ExecuteAsync(
					app,
					$"CALL workflow.sp_send_messages('{HUB}', ARRAY['seeded'], ARRAY['message'], ARRAY[CURRENT_TIMESTAMP], ARRAY[FALSE], ARRAY[NULL]::TEXT[], ARRAY[NULL]::TIMESTAMPTZ[], ARRAY[NULL]::TEXT[], ARRAY[NULL]::TEXT[])",
					ct).ConfigureAwait(true);
			}

			Assert.Equal(
				["old-way", "seeded"],
				await ReadStringsAsync(database, $"SELECT instance_id FROM workflow.instances WHERE hub = '{HUB}' ORDER BY 1", ct).ConfigureAwait(true));
			Assert.Equal(["1"], await ReadStringsAsync(database, $"SELECT count(*)::TEXT FROM workflow.step_messages WHERE hub = '{HUB}'", ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHost_RefusesToStart_BeforeTheNewScript_AndStartsAfterIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string role = "upgrade_" + Guid.NewGuid().ToString("N");
		ScratchDatabase database = await CreatePreviousVersionAsync(role, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			// A host that only writes (a client or an API process) registers the same store, so it runs the same check.
			using (SchemaCheckHost older = new(database.DataSource, static services => Register(services)))
			{
				WorkflowStoreConfigurationException exception = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(() => older.StartAsync(ct)).ConfigureAwait(true);

				Assert.Contains("version 1", exception.Message, StringComparison.Ordinal);
				Assert.Contains("version 2", exception.Message, StringComparison.Ordinal);
				Assert.False(older.WorkerStarted);
			}

			await ApplyNewScriptAsync(database, ct).ConfigureAwait(true);

			using SchemaCheckHost current = new(database.DataSource, static services => Register(services));
			await current.StartAsync(ct).ConfigureAwait(true);

			Assert.True(current.WorkerStarted);
			Assert.Empty(current.Warnings);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStore_WithoutAGenericHost_IsNotChecked_AndStartsOnTheOlderSchema()
	{
		// The gap, recorded and not closed: the check is a hosted service, so a process that builds the store by hand and
		// never starts a host reaches the older schema unchecked. The two other gaps (an unreachable database, a missing
		// grant) are the warning cases of SchemaVersionCheckDatabaseTests.
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreatePreviousVersionAsync("upgrade_" + Guid.NewGuid().ToString("N"), ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			PostgreSqlWorkflowStore store = new(database.DataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = HUB, EnableListenNotify = false }), NullLogger<PostgreSqlWorkflowStore>.Instance);
			await using (store.ConfigureAwait(true))
			{
				await store.StartAsync(ct).ConfigureAwait(true);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ThePackage_ListsEveryScriptOfTheSchemasItCarries_TheNewOneIncluded()
	{
		string root = PostgreSqlContainerFixture.FindRepositoryRoot();
		using JsonDocument content = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "package-content.json"), TestContext.Current.CancellationToken).ConfigureAwait(true));
		string[] listed = [.. content.RootElement.GetProperty("packages").GetProperty("GoldBull.Workflow.Store.PostgreSQL").GetProperty("files").EnumerateArray().Select(static file => file.GetString()!).Where(static file => file.StartsWith("database/postgresql/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
		string[] onDisk = [.. _schemas.SelectMany(schema => SchemaScripts.List(schema).Select(script => $"database/postgresql/{schema}/{Path.GetFileName(script.Path)}")).Order(StringComparer.Ordinal)];

		Assert.Equal(onDisk, listed);
		Assert.Contains(listed, static file => file.EndsWith(SCRIPT_SLUG, StringComparison.Ordinal));
	}

	private static string RoutinesSql => $"SELECT p.proname || ' ' || pg_get_userbyid(p.proowner) || ' ' || CASE WHEN EXISTS (SELECT 1 FROM aclexplode(p.proacl) AS a WHERE a.grantee = 0) THEN 'public' ELSE 'no-public' END FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname IN ({ROUTINES}) ORDER BY 1";

	private static string DataSql => $"""
		SELECT 'instance ' || instance_id || ' ' || run_status FROM workflow.instances WHERE hub = '{HUB}'
		UNION ALL SELECT 'step ' || instance_id || ' ' || execution_id || ' ' || payload FROM workflow.step_messages WHERE hub = '{HUB}'
		UNION ALL SELECT 'message ' || target_instance_id || ' ' || payload FROM workflow.messages WHERE hub = '{HUB}'
		UNION ALL SELECT 'approval ' || approval_id || ' ' || status FROM workflow.approvals WHERE hub = '{HUB}'
		ORDER BY 1
		""";

	private static string GrantsSql(string role) => $"SELECT p.proname || ' ' || r.rolname || ' ' || a.privilege_type || ' ' || a.is_grantable::TEXT FROM pg_proc AS p CROSS JOIN LATERAL aclexplode(p.proacl) AS a JOIN pg_roles AS r ON r.oid = a.grantee WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname IN ({ROUTINES}) AND r.rolname = '{role}' ORDER BY 1";

	private static void Register(IServiceCollection services)
		=> services.AddPostgreSqlWorkflowStore(static options => options.HubName = HUB);

	/// <summary>Creates a database, applies every script before the new one in order, then seeds data and a role with grants.</summary>
	private async Task<ScratchDatabase> CreatePreviousVersionAsync(string role, CancellationToken cancellationToken)
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, cancellationToken).ConfigureAwait(false);
		int number = SchemaScripts.List("workflow").Single(static script => script.Path.EndsWith(SCRIPT_SLUG, StringComparison.Ordinal)).Number;
		foreach ((_, string path) in SchemaScripts.List("core"))
		{
			await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
		}

		foreach ((_, string path) in SchemaScripts.List("workflow").Where(script => script.Number < number))
		{
			await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
		}

		// Data written the old way, then a login that holds EXECUTE with grant option on each of the seven routines.
		await ExecuteAsync(database.DataSource, "CALL workflow.sp_ensure_partitions()", cancellationToken).ConfigureAwait(false);
		await ExecuteAsync(
			database.DataSource,
			$"""
			CALL workflow.sp_create_workflow('{HUB}', 'seeded', 'execution', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, NULL);
			INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload) VALUES ('{HUB}', 'seeded', 'execution', 'step-1'), ('{HUB}', 'seeded', 'execution', 'step-2');
			INSERT INTO workflow.approvals (hub, approval_id, instance_id, execution_id, task_scheduled_id, group_name, description, requested_at, expires_at)
			VALUES ('{HUB}', 'approval', 'seeded', 'execution', 1, 'group', 'description', CURRENT_TIMESTAMP, CURRENT_TIMESTAMP + INTERVAL '1 hour');
			CREATE ROLE {role} LOGIN PASSWORD '{PASSWORD}';
			GRANT USAGE ON SCHEMA workflow TO {role};
			DO $BODY$
			DECLARE
				v_routine REGPROCEDURE;
			BEGIN
				FOR v_routine IN SELECT p.oid::REGPROCEDURE FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname IN ({ROUTINES}) LOOP
					EXECUTE format('GRANT EXECUTE ON ROUTINE %s TO {role} WITH GRANT OPTION', v_routine);
				END LOOP;
			END;
			$BODY$;
			""",
			cancellationToken).ConfigureAwait(false);
		return database;
	}

	/// <summary>Runs the new script, found by its slug, as one command.</summary>
	private static async Task ApplyNewScriptAsync(ScratchDatabase database, CancellationToken cancellationToken)
	{
		string path = SchemaScripts.List("workflow").Single(static script => script.Path.EndsWith(SCRIPT_SLUG, StringComparison.Ordinal)).Path;
		await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Claims both seeded step messages the old way, by the three arguments the claim had, and returns their ids.</summary>
	private static async Task<(Guid Message, Guid Token)[]> ClaimTwoAsync(NpgsqlDataSource app, CancellationToken cancellationToken)
	{
		List<(Guid Message, Guid Token)> claimed = [];
		for (int attempt = 0; attempt < 2; attempt++)
		{
			NpgsqlCommand command = app.CreateCommand($"SELECT message_id, lock_token FROM workflow.fn_claim_step('{HUB}', 'worker', INTERVAL '1 minute')");
			await using (command.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					Assert.True(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
					claimed.Add((reader.GetGuid(0), reader.GetGuid(1)));
				}
			}
		}

		return [.. claimed];
	}

	private static async Task ExecuteAsync(NpgsqlDataSource dataSource, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private static Task<string[]> ReadStringsAsync(ScratchDatabase database, string sql, CancellationToken cancellationToken)
		=> ReadStringsAsync(database.DataSource, sql, cancellationToken);

	private static async Task<string[]> ReadStringsAsync(NpgsqlDataSource dataSource, string sql, CancellationToken cancellationToken)
	{
		List<string> rows = [];
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					rows.Add(reader.GetString(0));
				}
			}
		}

		return [.. rows];
	}
}
