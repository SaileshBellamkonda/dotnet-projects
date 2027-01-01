// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Asserts, against <c>information_schema</c>/<c>pg_catalog</c> on a live, freshly-provisioned database, that
/// <c>docs/dev/sql.md</c>'s hot-path audit-trigger exemption (its "Hot-Path Runtime Tables" section) is exactly what it
/// claims to be — a fixed, exhaustive list — rather than a prose promise nothing enforces.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every query in this file is a fixed, literal catalog lookup with no user input.")]
public sealed class SqlStandardsConformanceTests(PostgreSqlContainerFixture fixture)
{
	/// <summary>
	/// The exhaustive hot-path table list from the "Hot-Path Runtime Tables" section of <c>docs/dev/sql.md</c> — a table
	/// qualifies only if it was reviewed and
	/// added here explicitly.
	/// </summary>
	private static readonly IReadOnlySet<string> _hotPathTables = new HashSet<string>(StringComparer.Ordinal)
	{
		"instances", "executions", "history", "messages", "step_messages", "limit_keys", "fair_clocks",
	};

	/// <summary>Every table that is neither hot-path nor append-only, and so keeps full audit conformance.</summary>
	private static readonly IReadOnlyList<string> _auditedTables = ["hubs", "api_keys", "approvals", "approval_notices", "log_streams", "workers", "schedules", "schedule_revision_floors", "connector_definitions", "limits", "fairness_keys"];

	/// <summary>Every append-only table that is not hot-path: no update columns and no update trigger, its reads audited.</summary>
	private static readonly IReadOnlyList<string> _appendOnlyTables = ["log_entries"];

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowSchema_HasExactlyTheDocumentedSetOfLogicalTables()
	{
		List<string> tables = await GetLogicalTableNamesAsync();

		Assert.Equal(
			_hotPathTables.Union(_auditedTables).Union(_appendOnlyTables).Order(StringComparer.Ordinal),
			tables.Order(StringComparer.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task HotPathAndAppendOnlyTables_AreExactlyTheOnesWithNoUpdateTrigger()
	{
		List<string> tables = await GetLogicalTableNamesAsync();
		HashSet<string> tablesWithoutUpdateTrigger = [];

		foreach (string table in tables)
		{
			if (!await HasUpdateTriggerAsync(table))
			{
				tablesWithoutUpdateTrigger.Add(table);
			}
		}

		Assert.Equal(_hotPathTables.Union(_appendOnlyTables).Order(StringComparer.Ordinal), tablesWithoutUpdateTrigger.Order(StringComparer.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Hubs_IsNotHotPath_AndKeepsItsUpdateTrigger()
	{
		Assert.True(await HasUpdateTriggerAsync("hubs"), "workflow.hubs is explicitly not hot-path (\"Hot-Path Runtime Tables\" in docs/dev/sql.md) and must keep its BEFORE UPDATE audit trigger.");
	}

	[Theory]
	[InlineData("fn_query_workflows")]
	[InlineData("fn_count_workflows")]
	[InlineData("fn_get_workflow_trend")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AReaderWithOptionalFilters_IsPlannedForTheArgumentsOfEachCall(string function)
	{
		// A generic plan cannot leave out the filters a call does not use. The count and the trend take those of the list.
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			SELECT 'plan_cache_mode=force_custom_plan' = ANY(p.proconfig)
			FROM pg_catalog.pg_proc p
			WHERE p.pronamespace = to_regnamespace('workflow') AND p.proname = @function
			""");
		await using (command.ConfigureAwait(true))
		{
			_ = command.Parameters.AddWithValue("function", function);

			Assert.Equal(true, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryWorkflowTable_HasATableLevelComment()
	{
		List<string> tables = await GetLogicalTableNamesAsync();

		const string sql = """
			SELECT C.RELNAME, OBJ_DESCRIPTION(C.OID, 'pg_class') AS COMMENT
			FROM PG_CATALOG.PG_CLASS C
			JOIN PG_CATALOG.PG_NAMESPACE N ON N.OID = C.RELNAMESPACE
			WHERE N.NSPNAME = 'workflow' AND C.RELKIND IN ('r', 'p') AND NOT C.RELISPARTITION
			""";

		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
				await using (reader.ConfigureAwait(false))
				{
					Dictionary<string, string?> comments = new(StringComparer.Ordinal);
					while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(true))
					{
						comments[reader.GetString(0)] = await reader.IsDBNullAsync(1, TestContext.Current.CancellationToken).ConfigureAwait(true) ? null : reader.GetString(1);
					}

					foreach (string table in tables)
					{
						Assert.True(comments.TryGetValue(table, out string? comment) && !string.IsNullOrWhiteSpace(comment), $"WORKFLOW.{table} is missing a table-level COMMENT ON.");
					}
				}
			}
		}
	}

	/// <summary>
	/// Gets every logical (non-partition-child) table in the <c>WORKFLOW</c> schema — the partitioned
	/// <c>EXECUTIONS</c>/<c>HISTORY</c> parents themselves (<c>relkind = 'p'</c>) count once each; their monthly
	/// partition children (<c>relispartition = true</c>) are excluded, since they aren't independently reviewed
	/// objects.
	/// </summary>
	private async Task<List<string>> GetLogicalTableNamesAsync()
	{
		const string sql = """
			SELECT C.RELNAME
			FROM PG_CATALOG.PG_CLASS C
			JOIN PG_CATALOG.PG_NAMESPACE N ON N.OID = C.RELNAMESPACE
			WHERE N.NSPNAME = 'workflow' AND C.RELKIND IN ('r', 'p') AND NOT C.RELISPARTITION
			""";

		List<string> tables = [];

		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))
					{
						tables.Add(reader.GetString(0));
					}
				}
			}
		}

		return tables;
	}

	/// <summary>
	/// Determines whether <paramref name="table"/> (in the <c>WORKFLOW</c> schema) has a <c>BEFORE UPDATE</c> trigger.
	/// </summary>
	private async Task<bool> HasUpdateTriggerAsync(string table)
	{
		const string sql = """
			SELECT EXISTS (
				SELECT 1 FROM INFORMATION_SCHEMA.TRIGGERS
				WHERE TRIGGER_SCHEMA = 'workflow' AND EVENT_OBJECT_TABLE = @P_TABLE AND EVENT_MANIPULATION = 'UPDATE'
			)
			""";

		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("P_TABLE", table);
				return (bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!;
			}
		}
	}
}
