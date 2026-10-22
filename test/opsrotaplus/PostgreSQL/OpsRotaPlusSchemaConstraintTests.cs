// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves what the <c>opsrotaplus</c> constraints, indexes and escalation target trigger accept and reject.
/// </summary>
/// <remarks>
/// Raw SQL against the shared PostgreSQL container, because these are properties of the schema, not of the store. Every
/// test builds its own rows, so the tests do not interfere with each other.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is a fixed literal of this class; every value is a bound parameter.")]
public sealed class OpsRotaPlusSchemaConstraintTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Theory]
	[InlineData("", "name", "chk_assignment_groups_group_id")]
	[InlineData("id", "", "chk_assignment_groups_group_name")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AssignmentGroup_WithAnEmptyIdentifier_IsRejected(string groupId, string groupName, string constraintName)
	{
		ArgumentNullException.ThrowIfNull(groupId);
		ArgumentNullException.ThrowIfNull(groupName);
		string unique = Guid.NewGuid().ToString("N");

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
			"INSERT INTO opsrotaplus.assignment_groups (group_id, group_name) VALUES ($1, $2)",
			groupId.Length == 0 ? groupId : unique,
			groupName.Length == 0 ? groupName : unique)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
		Assert.Equal(constraintName, exception.ConstraintName);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EscalationMatrix_WithALevelBelowOne_IsRejected(int level)
	{
		Guid groupId = await InsertAssignmentGroupAsync().ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => InsertReassignAsync(groupId, level, groupId, isActive: true)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
		Assert.Equal("chk_escalation_matrix_level", exception.ConstraintName);
	}

	[Theory]
	[InlineData("workflow", """["workflow_name","workflow_version"]""")]
	[InlineData("ansible", """["job_template_id"]""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AutomationRule_WithAnArrayAsToolConfiguration_IsRejected(string tool, string toolConfig)
	{
		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
			"INSERT INTO opsrotaplus.automation_rules (tool, tool_config, is_active) VALUES ($1, $2::JSONB, FALSE)",
			tool,
			toolConfig)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
		Assert.Equal("chk_automation_tool_config", exception.ConstraintName);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EscalationMatrix_InactiveRow_DoesNotReserveItsLevel()
	{
		Guid groupId = await InsertAssignmentGroupAsync().ConfigureAwait(true);
		Guid inactiveId = await InsertReassignAsync(groupId, level: 1, groupId, isActive: false).ConfigureAwait(true);

		Guid activeId = await InsertReassignAsync(groupId, level: 1, groupId, isActive: true).ConfigureAwait(true);

		Assert.NotEqual(inactiveId, activeId);
		PostgresException second = await Assert.ThrowsAsync<PostgresException>(
			() => InsertReassignAsync(groupId, level: 1, groupId, isActive: true)).ConfigureAwait(true);
		Assert.Equal(PostgresErrorCodes.UniqueViolation, second.SqlState);
		PostgresException reactivated = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync("UPDATE opsrotaplus.escalation_matrix SET is_active = TRUE WHERE id = $1", inactiveId)).ConfigureAwait(true);
		Assert.Equal(PostgresErrorCodes.UniqueViolation, reactivated.SqlState);
	}

	[Theory]
	[InlineData("reassign")]
	[InlineData("notify")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EscalationMatrix_WhoseTargetGroupWasDeleted_CanBeDeactivatedButNotRetargeted(string action)
	{
		Guid groupId = await InsertAssignmentGroupAsync().ConfigureAwait(true);
		bool isReassign = action == "reassign";
		Guid targetId = isReassign
			? await InsertAssignmentGroupAsync().ConfigureAwait(true)
			: await ScalarAsync<Guid>("INSERT INTO core.groups (name) VALUES ($1) RETURNING id", $"target-{Guid.NewGuid():N}").ConfigureAwait(true);
		Guid matrixId = await ScalarAsync<Guid>(
			"INSERT INTO opsrotaplus.escalation_matrix (assignment_group_id, action, target_group_id, notification_type) VALUES ($1, $2, $3, 'email') RETURNING id",
			groupId,
			action,
			targetId).ConfigureAwait(true);
		await ExecuteAsync(
			isReassign ? "DELETE FROM opsrotaplus.assignment_groups WHERE id = $1" : "DELETE FROM core.groups WHERE id = $1",
			targetId).ConfigureAwait(true);

		await ExecuteAsync("UPDATE opsrotaplus.escalation_matrix SET is_active = FALSE WHERE id = $1", matrixId).ConfigureAwait(true);

		Assert.False(await ScalarAsync<bool>("SELECT is_active FROM opsrotaplus.escalation_matrix WHERE id = $1", matrixId).ConfigureAwait(true));
		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync("UPDATE opsrotaplus.escalation_matrix SET target_group_id = $2 WHERE id = $1", matrixId, Guid.NewGuid())).ConfigureAwait(true);
		Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
	}

	[Theory]
	[InlineData("assignment_groups", "description = 'changed'")]
	[InlineData("shift_roster", "priority = priority + 1")]
	[InlineData("escalation_matrix", "delay_seconds = delay_seconds + 1")]
	[InlineData("automation_rules", "sort_order = sort_order + 1")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AuditColumns_MoveOnlyWhenAnUpdateChangesTheRow(string table, string change)
	{
		Guid id = await InsertRowAsync(table).ConfigureAwait(true);
		string read = $"SELECT updated_at FROM opsrotaplus.{table} WHERE id = $1";
		DateTime inserted = await ScalarAsync<DateTime>(read, id).ConfigureAwait(true);

		await ExecuteAsync($"UPDATE opsrotaplus.{table} SET id = id WHERE id = $1", id).ConfigureAwait(true);
		DateTime afterNoOp = await ScalarAsync<DateTime>(read, id).ConfigureAwait(true);
		await ExecuteAsync($"UPDATE opsrotaplus.{table} SET {change} WHERE id = $1", id).ConfigureAwait(true);
		DateTime afterChange = await ScalarAsync<DateTime>(read, id).ConfigureAwait(true);

		Assert.Equal(inserted, afterNoOp);
		Assert.True(afterChange > inserted);
	}

	[Theory]
	[InlineData("idx_assignment_groups_active")]
	[InlineData("idx_shift_roster_group")]
	[InlineData("idx_shift_roster_group_user_time")]
	[InlineData("idx_shift_roster_virtual")]
	[InlineData("idx_escalation_matrix_active")]
	[InlineData("idx_automation_rules_active")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Schema_DoesNotCarryARedundantIndex(string indexName)
	{
		long count = await ScalarAsync<long>(
			"SELECT count(*) FROM pg_indexes WHERE schemaname = 'opsrotaplus' AND indexname = $1",
			indexName).ConfigureAwait(true);

		Assert.Equal(0, count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Schema_KeepsTheForeignKeyIndexAndMakesTheLevelIndexPartial()
	{
		const string sql = "SELECT indexdef FROM pg_indexes WHERE schemaname = 'opsrotaplus' AND indexname = $1";

		string foreignKeyIndex = await ScalarAsync<string>(sql, "idx_escalation_matrix_group").ConfigureAwait(true);
		string levelIndex = await ScalarAsync<string>(sql, "idx_escalation_matrix_group_level").ConfigureAwait(true);

		Assert.DoesNotContain("WHERE", foreignKeyIndex, StringComparison.Ordinal);
		Assert.Contains("UNIQUE", levelIndex, StringComparison.Ordinal);
		Assert.EndsWith("WHERE is_active", levelIndex, StringComparison.Ordinal);
	}

	private Task<Guid> InsertAssignmentGroupAsync()
	{
		string unique = Guid.NewGuid().ToString("N");
		return ScalarAsync<Guid>(
			"INSERT INTO opsrotaplus.assignment_groups (group_id, group_name) VALUES ($1, $2) RETURNING id",
			unique,
			$"Schema constraint test group {unique}");
	}

	private async Task<Guid> InsertRowAsync(string table)
	{
		if (table == "automation_rules")
		{
			return await ScalarAsync<Guid>("INSERT INTO opsrotaplus.automation_rules (tool, tool_config, is_active) VALUES ('workflow', '{\"workflow_name\": \"w\", \"workflow_version\": \"1\"}', FALSE) RETURNING id").ConfigureAwait(false);
		}

		Guid groupId = await InsertAssignmentGroupAsync().ConfigureAwait(false);

		return table switch
		{
			"assignment_groups" => groupId,
			"shift_roster" => await ScalarAsync<Guid>(
				"INSERT INTO opsrotaplus.shift_roster (assignment_group_id, user_id, start_time, end_time) VALUES ($1, $2, now(), now() + INTERVAL '1 hour') RETURNING id",
				groupId,
				Guid.NewGuid()).ConfigureAwait(false),
			_ => await InsertReassignAsync(groupId, level: 1, groupId, isActive: true).ConfigureAwait(false),
		};
	}

	private Task<Guid> InsertReassignAsync(Guid groupId, int level, Guid targetGroupId, bool isActive)
		=> ScalarAsync<Guid>(
			"INSERT INTO opsrotaplus.escalation_matrix (assignment_group_id, level, action, target_group_id, is_active) VALUES ($1, $2, 'reassign', $3, $4) RETURNING id",
			groupId,
			level,
			targetGroupId,
			isActive);

	private async Task ExecuteAsync(string sql, params object[] values)
	{
		NpgsqlCommand command = CreateCommand(sql, values);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<T> ScalarAsync<T>(string sql, params object[] values)
	{
		NpgsqlCommand command = CreateCommand(sql, values);
		await using (command.ConfigureAwait(false))
		{
			return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		}
	}

	private NpgsqlCommand CreateCommand(string sql, object[] values)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		foreach (object value in values)
		{
			_ = command.Parameters.Add(new NpgsqlParameter { Value = value });
		}

		return command;
	}
}
