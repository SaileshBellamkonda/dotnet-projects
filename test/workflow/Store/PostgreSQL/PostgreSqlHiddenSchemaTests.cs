// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The hidden flag of an instance as the <c>workflow</c> scripts declare it: the column, the defaulted parameter each routine
/// that writes or filters it takes, the result column of each routine that returns a snapshot, and what the routines
/// answer when called.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; values are bound parameters.")]
public sealed partial class PostgreSqlHiddenSchemaTests(PostgreSqlContainerFixture fixture)
{
	private readonly string _hub = $"hidden-schema-{Guid.NewGuid():N}";

	private NpgsqlDataSource? _ownDataSource;

	/// <summary>Gets the shared database, or the own one of the test that made one.</summary>
	private NpgsqlDataSource DataSource => _ownDataSource ?? fixture.DataSource;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheInstancesTable_HasANotNullHiddenFlag_ThatDefaultsToFalse()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string[] column = await ReadStringsAsync("""
			SELECT data_type::TEXT || ' ' || is_nullable::TEXT || ' ' || column_default::TEXT
			FROM information_schema.columns
			WHERE table_schema = 'workflow' AND table_name = 'instances' AND column_name = 'is_hidden'
			""", ct).ConfigureAwait(true);

		Assert.Equal(["boolean NO false"], column);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheExecutionsTable_HasAGeneratedEntityFlag_OnTheTableAndOnEveryPartition()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);

		string[] column = await ReadStringsAsync("""
			SELECT data_type::TEXT || ' ' || is_generated::TEXT || ' ' || generation_expression::TEXT
			FROM information_schema.columns
			WHERE table_schema = 'workflow' AND table_name = 'executions' AND column_name = 'is_entity'
			""", ct).ConfigureAwait(true);
		string[] partitions = await ReadStringsAsync("""
			SELECT c.relname::TEXT || ' ' || COALESCE(a.attgenerated::TEXT, 'missing')
			FROM pg_inherits AS i
			JOIN pg_class AS c ON c.oid = i.inhrelid
			LEFT JOIN pg_attribute AS a ON a.attrelid = c.oid AND a.attname = 'is_entity' AND NOT a.attisdropped
			WHERE i.inhparent = 'workflow.executions'::REGCLASS
			""", ct).ConfigureAwait(true);

		Assert.StartsWith("boolean ALWAYS ", Assert.Single(column), StringComparison.Ordinal);
		Assert.NotEmpty(partitions);
		Assert.All(partitions, partition => Assert.EndsWith(" s", partition, StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnExecution_IsAnEntity_WhenItsInstanceIdFollowsTheEntityConvention()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		NpgsqlCommand insert = fixture.DataSource.CreateCommand("""
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status)
			SELECT @hub, instance_id, 'execution', CURRENT_TIMESTAMP, 'Name', 'Completed'
			FROM unnest(ARRAY['@name@key', 'plain', '@only-one-at']) AS instance_id
			""");
		await using (insert.ConfigureAwait(false))
		{
			_ = insert.Parameters.AddWithValue("hub", _hub);
			_ = await insert.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
		}

		string[] flags = await ReadStringsAsync(
			"SELECT instance_id || ' ' || is_entity::TEXT FROM workflow.executions WHERE hub = @hub ORDER BY 1", ct).ConfigureAwait(true);

		Assert.Equal(["@name@key true", "@only-one-at false", "plain false"], flags);
	}

	[Theory]
	[InlineData("sp_create_workflow", "p_is_hidden boolean")]
	[InlineData("sp_checkpoint_workflow", "p_workflow_bootstrap_is_hidden boolean[]")]
	[InlineData("sp_send_messages", "p_bootstrap_is_hidden boolean[]")]
	[InlineData("fn_query_workflows", "p_include_hidden boolean")]
	[InlineData("fn_count_workflows", "p_include_hidden boolean")]
	[InlineData("fn_get_workflow_trend", "p_include_hidden boolean")]
	[InlineData("fn_get_recent_runs", "p_include_hidden boolean")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARoutine_TakesTheHiddenParameter_FollowedOnlyByDefaultedOnes(string routine, string parameter)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string[] arguments = await ReadStringsAsync("""
			SELECT pg_get_function_arguments(p.oid)
			FROM pg_proc AS p
			WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname = @value
			""", ct, routine).ConfigureAwait(true);

		// One overload only, and every parameter after the hidden one has a default, so a call that stops at the hidden one still binds.
		Assert.Matches($", (IN )?{Regex.Escape(parameter)} DEFAULT [^,]+(, (IN |INOUT )?[a-z_]+ [^,]+ DEFAULT [^,]+)*$", Assert.Single(arguments));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSendProcedure_TakesTheParentOfTheInstanceItStarts_AsDefaultedArrays()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string[] arguments = await ReadStringsAsync("""
			SELECT pg_get_function_arguments(p.oid)
			FROM pg_proc AS p
			WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname = 'sp_send_messages'
			""", ct).ConfigureAwait(true);

		string signature = Assert.Single(arguments);
		Assert.Contains("p_bootstrap_parent_instance_ids text[] DEFAULT NULL::text[]", signature, StringComparison.Ordinal);
		Assert.Contains("p_bootstrap_parent_execution_ids text[] DEFAULT NULL::text[]", signature, StringComparison.Ordinal);
		Assert.Contains("p_bootstrap_parent_task_ids integer[] DEFAULT NULL::integer[]", signature, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASend_StoresTheParent_OnTheExecutionItCreatesForEachChild()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);

		await SendChildStartsAsync(
			["child-1", "child-2"],
			parentInstances: ["parent-1", "parent-2"],
			parentExecutions: ["parent-exec-1", "parent-exec-2"],
			parentTasks: [11, 22],
			ct).ConfigureAwait(true);

		Assert.Equal(
			["child-1 parent-1 parent-exec-1 11", "child-2 parent-2 parent-exec-2 22"],
			await ReadParentsAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASend_ReadsAShorterParentArray_AsNullForTheMissingElements_WithoutOneArrayDecidingTheOthers()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);

		// The instance ids array is the longest. The first parent array stops after one element and the third is absent
		// altogether: each column takes only what its own array holds.
		await SendChildStartsAsync(
			["child-1", "child-2"],
			parentInstances: ["parent-1"],
			parentExecutions: ["parent-exec-1", "parent-exec-2"],
			parentTasks: null,
			ct).ConfigureAwait(true);

		Assert.Equal(
			["child-1 parent-1 parent-exec-1 -", "child-2 - parent-exec-2 -"],
			await ReadParentsAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASend_LeavesTheParentOfAnInstanceThatAlreadyExists_AndCreatesNoExecution()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		await CreateAsync("child-1", hidden: false, ct).ConfigureAwait(true);

		await SendChildStartsAsync(
			["child-1"],
			parentInstances: ["parent-1"],
			parentExecutions: ["parent-exec-1"],
			parentTasks: [11],
			ct).ConfigureAwait(true);

		Assert.Equal(["child-1 - - -"], await ReadParentsAsync(ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("fn_get_workflow_state")]
	[InlineData("fn_get_all_execution_states")]
	[InlineData("fn_query_workflows")]
	[InlineData("fn_get_recent_runs")]
	[InlineData("fn_get_child_workflows")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASnapshotFunction_ReturnsTheHiddenFlag(string function)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string[] result = await ReadStringsAsync("""
			SELECT pg_get_function_result(p.oid)
			FROM pg_proc AS p
			WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname = @value
			""", ct, function).ConfigureAwait(true);

		Assert.Contains("is_hidden boolean", Assert.Single(result), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHiddenInstance_IsLeftOutOfTheFilteredReads_UnlessAsked_AndReturnedByItsId()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		await CreateAsync("hidden", hidden: true, ct).ConfigureAwait(true);
		await CreateAsync("visible", hidden: false, ct).ConfigureAwait(true);

		Assert.Equal(["1"], await ReadStringsAsync(
			"SELECT sum(status_count)::TEXT FROM workflow.fn_count_workflows(p_hub => @hub)", ct).ConfigureAwait(true));
		Assert.Equal(["2"], await ReadStringsAsync(
			"SELECT sum(status_count)::TEXT FROM workflow.fn_count_workflows(p_hub => @hub, p_include_hidden => TRUE)", ct).ConfigureAwait(true));

		Assert.Equal(["visible false"], await ReadStringsAsync(
			"SELECT instance_id || ' ' || is_hidden::TEXT FROM workflow.fn_query_workflows(p_hub => @hub) ORDER BY 1", ct).ConfigureAwait(true));
		Assert.Equal(["hidden true", "visible false"], await ReadStringsAsync(
			"SELECT instance_id || ' ' || is_hidden::TEXT FROM workflow.fn_query_workflows(p_hub => @hub, p_include_hidden => TRUE) ORDER BY 1", ct).ConfigureAwait(true));

		Assert.Equal(["visible false"], await ReadStringsAsync(
			"SELECT instance_id || ' ' || is_hidden::TEXT FROM workflow.fn_get_recent_runs(p_hub => @hub, p_name => 'Name', p_limit => 10) ORDER BY 1", ct).ConfigureAwait(true));
		Assert.Equal(["hidden true", "visible false"], await ReadStringsAsync(
			"SELECT instance_id || ' ' || is_hidden::TEXT FROM workflow.fn_get_recent_runs(p_hub => @hub, p_name => 'Name', p_limit => 10, p_include_hidden => TRUE) ORDER BY 1", ct).ConfigureAwait(true));

		Assert.Equal(["1"], await ReadStringsAsync(
			"SELECT sum(item_count)::TEXT FROM workflow.fn_get_workflow_trend(p_hub => @hub, p_time_from => CURRENT_TIMESTAMP - INTERVAL '1 hour', p_time_to => CURRENT_TIMESTAMP + INTERVAL '1 hour', p_bucket => INTERVAL '1 day')", ct).ConfigureAwait(true));
		Assert.Equal(["2"], await ReadStringsAsync(
			"SELECT sum(item_count)::TEXT FROM workflow.fn_get_workflow_trend(p_hub => @hub, p_time_from => CURRENT_TIMESTAMP - INTERVAL '1 hour', p_time_to => CURRENT_TIMESTAMP + INTERVAL '1 hour', p_bucket => INTERVAL '1 day', p_include_hidden => TRUE)", ct).ConfigureAwait(true));

		Assert.Equal(["true"], await ReadStringsAsync(
			"SELECT is_hidden::TEXT FROM workflow.fn_get_workflow_state(p_hub => @hub, p_instance_id => 'hidden')", ct).ConfigureAwait(true));
		Assert.Equal(["true"], await ReadStringsAsync(
			"SELECT is_hidden::TEXT FROM workflow.fn_get_all_execution_states(p_hub => @hub, p_instance_id => 'hidden')", ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("idx_executions_listing_visible", "(hub, execution_created_at, instance_id, execution_id) WHERE ((NOT is_hidden) AND (NOT is_entity))")]
	[InlineData("idx_executions_name_created_at_visible", "(hub, name, execution_created_at, instance_id) WHERE (NOT is_hidden)")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnIndexOfTheVisibleExecutions_LeavesTheHiddenOnesOut(string index, string definition)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string[] definitions = await ReadStringsAsync(
			"SELECT indexdef FROM pg_indexes WHERE schemaname = 'workflow' AND indexname = @value", ct, index).ConfigureAwait(true);

		Assert.EndsWith(definition, Assert.Single(definitions), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("SELECT * FROM workflow.fn_query_workflows(p_hub => @hub, p_exclude_entities => TRUE)", "idx_executions_listing_visible")]
	[InlineData("SET LOCAL enable_seqscan = off; SET LOCAL enable_bitmapscan = off; SELECT * FROM workflow.fn_get_recent_runs(p_hub => @hub, p_name => 'Name', p_limit => 10)", "idx_executions_name_created_at_visible")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADefaultList_ReadsThroughTheIndexOfTheVisibleExecutions(string call, string index)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Which index the planner takes depends on the share of hidden rows in the whole partition, not of this hub. In the
		// shared database the rows other test classes leave decide that, so this test reads a database of its own.
		PostgreSqlOwnDatabase own = new(fixture);
		await using ConfiguredAsyncDisposable disposal = own.ConfigureAwait(true);
		_ownDataSource = await own.GetDataSourceAsync(ct).ConfigureAwait(true);
		await SeedMostlyHiddenExecutionsAsync(ct).ConfigureAwait(true);
		string[] partitionIndexes = await ReadStringsAsync("""
			SELECT c.relname::TEXT
			FROM pg_inherits AS i
			JOIN pg_class AS c ON c.oid = i.inhrelid
			JOIN pg_index AS x ON x.indexrelid = c.oid
			WHERE i.inhparent = to_regclass('workflow.' || @value)
				AND x.indrelid = (SELECT tableoid FROM workflow.executions WHERE hub = @hub LIMIT 1)
			""", ct, index).ConfigureAwait(true);

		// Only the index of the partition that holds the seeded rows counts: the empty ones are always scanned by index. A call
		// may begin with a SET LOCAL, which the rollback in ExplainAsync undoes: which plan the planner prefers for a table of a
		// few thousand rows swings with its statistics, so a row that asks only whether the index can serve the call takes
		// the sequential and bitmap scans away.
		string plans = await RoutinePlans.ExplainAsync(DataSource, call, _hub, ct).ConfigureAwait(true);

		Assert.Contains(partitionIndexes, partitionIndex => plans.Contains(partitionIndex, StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ANewestFirstList_WithoutEntities_ReadsNoEntityExecution()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		const int pageSize = 5;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		await SeedEntitiesNewerThanWorkflowsAsync(ct).ConfigureAwait(true);
		string partition = Assert.Single(await ReadStringsAsync(
			"SELECT DISTINCT c.relname::TEXT FROM workflow.executions AS e JOIN pg_class AS c ON c.oid = e.tableoid WHERE e.hub = @hub", ct).ConfigureAwait(true));
		string[] listingIndexes = await ReadStringsAsync("""
			SELECT c.relname::TEXT
			FROM pg_inherits AS i
			JOIN pg_class AS c ON c.oid = i.inhrelid
			JOIN pg_index AS x ON x.indexrelid = c.oid
			WHERE i.inhparent = to_regclass('workflow.idx_executions_listing_visible')
				AND x.indrelid = to_regclass('workflow.' || @value)
			""", ct, partition).ConfigureAwait(true);

		// The scans the planner may pick are limited to index scans, so that the rows the scan of the partition returned say
		// whether the list read past the entities, whatever statistics the other test classes left behind. The partition has a
		// second index on the same columns and order that holds the hidden and entity rows too (idx_executions_listing). With
		// the statistics the other classes leave, both cost almost the same and the planner may take that one, which reads and
		// drops every newer entity row. What the test proves is that the partial index lets the list skip them, so the other
		// index is marked invalid for this transaction, which the rollback in ExplainAsync undoes, and the planner cannot take it.
		string plans = await RoutinePlans.ExplainAsync(fixture.DataSource, $"""
			UPDATE pg_index SET indisvalid = FALSE
			WHERE indrelid = 'workflow.{partition}'::REGCLASS
				AND indexrelid IN (SELECT inhrelid FROM pg_inherits WHERE inhparent = 'workflow.idx_executions_listing'::REGCLASS);
			SET LOCAL enable_seqscan = off;
			SET LOCAL enable_bitmapscan = off;
			SELECT * FROM workflow.fn_query_workflows(p_hub => @hub, p_exclude_entities => TRUE, p_sort_descending => TRUE, p_page_size => {pageSize})
			""", _hub, logAnalyze: true, ct).ConfigureAwait(true);

		RoutinePlans.PlanScan scan = Assert.Single(RoutinePlans.ReadScans(plans), node => node.Table == partition);
		Assert.True(scan.Rows <= pageSize + 1, $"The scan of {partition} returned {scan.Rows} rows for a page of {pageSize}:{Environment.NewLine}{plans}");
		Assert.True(listingIndexes.Contains(scan.Index, StringComparer.Ordinal), $"The scan of {partition} used {scan.Index}, not one of the listing indexes ({string.Join(", ", listingIndexes)}):{Environment.NewLine}{plans}");
	}

	/// <summary>Seeds enough executions, nearly all hidden, that the planner has a reason to prefer one index over another.</summary>
	private async Task SeedMostlyHiddenExecutionsAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand command = DataSource.CreateCommand("""
			WITH seeded AS (
				SELECT 'seed-' || g AS instance_id, g % 100 <> 0 AS hidden, CURRENT_TIMESTAMP - make_interval(secs => g * 0.001) AS created_at
				FROM generate_series(1, 5000) AS g
			), instances AS (
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, is_hidden)
				SELECT @hub, s.instance_id, 'execution', s.created_at, 'Completed', s.hidden
				FROM seeded AS s
			)
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, is_hidden)
			SELECT @hub, s.instance_id, 'execution', s.created_at, 'Name', 'Completed', s.hidden
			FROM seeded AS s
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}

		NpgsqlCommand analyze = DataSource.CreateCommand("ANALYZE workflow.executions, workflow.instances");
		await using (analyze.ConfigureAwait(false))
		{
			_ = await analyze.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Seeds entity executions that are newer than the executions of the few workflows among them, all visible.</summary>
	private async Task SeedEntitiesNewerThanWorkflowsAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			WITH seeded AS (
				SELECT CASE WHEN g <= 20 THEN 'workflow-' ELSE '@entity@' END || g AS instance_id,
					CURRENT_TIMESTAMP - make_interval(secs => CASE WHEN g <= 20 THEN 10 + g * 0.001 ELSE g * 0.001 END) AS created_at
				FROM generate_series(1, 2020) AS g
			), instances AS (
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
				SELECT @hub, s.instance_id, 'execution', s.created_at, 'Completed'
				FROM seeded AS s
			)
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status)
			SELECT @hub, s.instance_id, 'execution', s.created_at, 'Name', 'Completed'
			FROM seeded AS s
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}

		NpgsqlCommand analyze = fixture.DataSource.CreateCommand("ANALYZE workflow.executions, workflow.instances");
		await using (analyze.ConfigureAwait(false))
		{
			_ = await analyze.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task EnsurePartitionsAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("CALL workflow.sp_ensure_partitions()");
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Sends one start message per target, each starting an instance named by the target, with the given parent arrays.</summary>
	private async Task SendChildStartsAsync(
		string[] targets,
		string?[]? parentInstances,
		string?[]? parentExecutions,
		int?[]? parentTasks,
		CancellationToken cancellationToken)
	{
		DateTime now = DateTime.UtcNow;
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			CALL workflow.sp_send_messages(
				p_hub => @hub,
				p_target_instance_ids => @targets,
				p_payloads => @payloads,
				p_available_ats => @createdAts,
				p_revives_terminal_instance => @revives,
				p_bootstrap_execution_ids => @executions,
				p_bootstrap_execution_created_ats => @createdAts,
				p_bootstrap_names => @names,
				p_bootstrap_versions => @versions,
				p_bootstrap_parent_instance_ids => @parentInstances,
				p_bootstrap_parent_execution_ids => @parentExecutions,
				p_bootstrap_parent_task_ids => @parentTasks)
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("targets", targets);
			_ = command.Parameters.AddWithValue("payloads", targets.Select(_ => "start").ToArray());
			_ = command.Parameters.AddWithValue("createdAts", targets.Select(_ => now).ToArray());
			_ = command.Parameters.AddWithValue("revives", targets.Select(_ => false).ToArray());
			_ = command.Parameters.AddWithValue("executions", targets.Select(target => $"{target}-exec").ToArray());
			_ = command.Parameters.AddWithValue("names", targets.Select(_ => "Name").ToArray());
			_ = command.Parameters.AddWithValue("versions", targets.Select(_ => "1.0").ToArray());
			_ = command.Parameters.Add(new NpgsqlParameter("parentInstances", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)parentInstances ?? DBNull.Value });
			_ = command.Parameters.Add(new NpgsqlParameter("parentExecutions", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)parentExecutions ?? DBNull.Value });
			_ = command.Parameters.Add(new NpgsqlParameter("parentTasks", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Integer) { Value = (object?)parentTasks ?? DBNull.Value });
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Reads the parent columns of every execution of the hub as <c>instance parent-instance parent-execution parent-task</c>, a dash for NULL.</summary>
	private async Task<string[]> ReadParentsAsync(CancellationToken cancellationToken) => await ReadStringsAsync("""
		SELECT instance_id || ' ' || COALESCE(parent_instance_id, '-') || ' ' || COALESCE(parent_execution_id, '-') || ' ' || COALESCE(parent_task_scheduled_id::TEXT, '-')
		FROM workflow.executions
		WHERE hub = @hub
		ORDER BY 1
		""", cancellationToken).ConfigureAwait(false);

	private async Task<string[]> ReadStringsAsync(string sql, CancellationToken cancellationToken, string? value = null)
	{
		List<string> rows = [];
		NpgsqlCommand command = DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			if (value is not null)
			{
				_ = command.Parameters.AddWithValue("value", value);
			}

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
