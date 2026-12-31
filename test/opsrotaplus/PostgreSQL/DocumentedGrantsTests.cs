// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves that a role with exactly the grants of <c>docs/guide/database-setup.md</c> can run every operation of the rota
/// store and cannot write the row-access audit.
/// </summary>
/// <remarks>
/// <see cref="_documentedGrants"/> holds the statements of the guide, so the two change together. The shared database has
/// no <c>workflow</c> schema, so the statements name <c>core</c> where the guide also names <c>workflow</c>, and the
/// revoke of the workflow key procedure is left out.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is a fixed literal of this class and a role name this class generates.")]
public sealed class DocumentedGrantsTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	private static readonly string[] _documentedGrants =
	[
		"GRANT USAGE ON SCHEMA CORE TO app_role",
		"GRANT EXECUTE ON ALL ROUTINES IN SCHEMA CORE TO app_role",
		"REVOKE EXECUTE ON PROCEDURE core.sp_record_row_access_set(TEXT, TEXT, JSONB[], INTERVAL) FROM app_role",
		"GRANT USAGE ON SCHEMA core, opsrotaplus TO app_role",
		"GRANT EXECUTE ON FUNCTION core.get_version(), opsrotaplus.get_version() TO app_role",
		"GRANT SELECT, INSERT, UPDATE, DELETE ON core.users, core.groups TO app_role",
		"GRANT SELECT, INSERT, DELETE ON core.group_members TO app_role",
		"GRANT SELECT, INSERT, UPDATE, DELETE ON opsrotaplus.assignment_groups, opsrotaplus.shift_roster, opsrotaplus.escalation_matrix, opsrotaplus.automation_rules TO app_role",
		"GRANT SELECT, INSERT, UPDATE ON opsrotaplus.alerts, opsrotaplus.notifications TO app_role",
		"GRANT SELECT, INSERT ON opsrotaplus.alert_automations TO app_role",
		"GRANT SELECT, INSERT ON opsrotaplus.alert_events TO app_role",
		"GRANT SELECT, INSERT, UPDATE ON opsrotaplus.ack_tokens TO app_role",
		"GRANT SELECT, INSERT, UPDATE ON opsrotaplus.overrides, opsrotaplus.calendar_feeds TO app_role",
		"GRANT SELECT, INSERT, UPDATE, DELETE ON opsrotaplus.sla_targets TO app_role",
		"GRANT EXECUTE ON PROCEDURE opsrotaplus.sp_assign_alert(UUID, UUID, INTEGER, UUID) TO app_role",
	];

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RoleWithTheDocumentedGrants_RunsEveryRotaStoreOperation()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = await CreateApplicationDataSourceAsync(cancellationToken).ConfigureAwait(true);
		await using (dataSource.ConfigureAwait(true))
		{
			ServiceCollection services = [];
			services.AddSingleton(dataSource);
			services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
			services.AddOpsRotaPlusPostgreSQL();
			ServiceProvider provider = services.BuildServiceProvider();
			await using (provider.ConfigureAwait(true))
			{
				IOpsRotaPlusDataOperations store = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
				await UseUsersAndGroupsAsync(store, cancellationToken).ConfigureAwait(true);
				await UseRotaAsync(store, cancellationToken).ConfigureAwait(true);
				await UseAutomationRulesAsync(store, cancellationToken).ConfigureAwait(true);
				await UseAlertsAsync(store, provider.GetRequiredService<IOpsRotaPlusAlertStore>(), cancellationToken).ConfigureAwait(true);
				await UseIntakeAndTokensAsync(store, provider, cancellationToken).ConfigureAwait(true);
				await UseSlaTargetsAsync(store, provider.GetRequiredService<IOpsRotaPlusSlaStore>(), cancellationToken).ConfigureAwait(true);
				await UseOverridesAndFeedsAsync(store, provider, cancellationToken).ConfigureAwait(true);
			}
		}
	}

	[Theory]
	[InlineData("""CALL core.sp_record_row_access_set('core', 'users', ARRAY['{"id": "forged"}'::JSONB])""")]
	[InlineData("""INSERT INTO core.audit_table_row_last_accessed (table_schema, table_name, primary_key_data) VALUES ('core', 'users', '{"id": "forged"}')""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RoleWithTheDocumentedGrants_CannotWriteTheRowAccessAudit(string statement)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = await CreateApplicationDataSourceAsync(cancellationToken).ConfigureAwait(true);
		await using (dataSource.ConfigureAwait(true))
		{
			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
				() => ExecuteAsync(dataSource, statement, cancellationToken)).ConfigureAwait(true);

			Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RoleWithTheDocumentedGrants_StillReadsThroughAnAuditingFunction()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string name = $"grants-{Guid.NewGuid():N}";
		await ExecuteAsync(fixture.DataSource, $"INSERT INTO core.applications (name) VALUES ('{name}')", cancellationToken).ConfigureAwait(true);
		NpgsqlDataSource dataSource = await CreateApplicationDataSourceAsync(cancellationToken).ConfigureAwait(true);
		await using (dataSource.ConfigureAwait(true))
		{
			// The function records the access as its owner, which the revoke from the application role does not reach.
			await ExecuteAsync(dataSource, $"SELECT * FROM core.fn_get_application_by_name('{name}')", cancellationToken).ConfigureAwait(true);
		}
	}

	private static async Task UseUsersAndGroupsAsync(IOpsRotaPlusDataOperations store, CancellationToken cancellationToken)
	{
		string unique = $"grants-{Guid.NewGuid():N}";
		Guid userId = await store.CreateUserAsync(new UserCreateRequest { UserId = unique, Email = $"{unique}@example.test" }, cancellationToken).ConfigureAwait(false);
		_ = await store.GetUserByIdAsync(userId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetUserByExternalIdAsync(unique, cancellationToken).ConfigureAwait(false);
		_ = await store.GetActiveUserIdsAsync(cancellationToken).ConfigureAwait(false);
		_ = await store.GetActiveUsersAsync(cancellationToken).ConfigureAwait(false);
		_ = await store.GetUsersByIdsAsync([userId], cancellationToken).ConfigureAwait(false);
		Assert.True(await store.UpdateUserAsync(new UserUpdateRequest { Id = userId, FullName = "Grants" }, cancellationToken).ConfigureAwait(false));

		Guid groupId = await store.CreateGroupAsync(new GroupCreateRequest { Name = unique }, cancellationToken).ConfigureAwait(false);
		_ = await store.GetGroupByIdAsync(groupId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetGroupByNameAsync(unique, cancellationToken).ConfigureAwait(false);
		_ = await store.GetActiveGroupIdsAsync(cancellationToken).ConfigureAwait(false);
		_ = await store.GetActiveGroupsAsync(cancellationToken).ConfigureAwait(false);
		Assert.True(await store.UpdateGroupAsync(new GroupUpdateRequest { Id = groupId, Description = "Grants" }, cancellationToken).ConfigureAwait(false));

		Assert.True(await store.AddUserToGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(false));
		Assert.True(await store.IsUserInGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(false));
		_ = await store.GetActiveUsersInGroupAsync(groupId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetActiveGroupsForUserAsync(userId, cancellationToken).ConfigureAwait(false);
		Assert.True(await store.RemoveUserFromGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(false));

		Assert.True(await store.DeactivateUserAsync(userId, cancellationToken).ConfigureAwait(false));
		Assert.True(await store.DeactivateGroupAsync(groupId, cancellationToken).ConfigureAwait(false));
		Assert.True(await store.DeleteUserAsync(userId, cancellationToken).ConfigureAwait(false));
		Assert.True(await store.DeleteGroupAsync(groupId, cancellationToken).ConfigureAwait(false));
	}

	private static async Task UseRotaAsync(IOpsRotaPlusDataOperations store, CancellationToken cancellationToken)
	{
		string unique = $"grants-{Guid.NewGuid():N}";
		Guid groupId = await store.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = unique, GroupName = unique }, cancellationToken).ConfigureAwait(false);
		_ = await store.GetAssignmentGroupByIdAsync(groupId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetAssignmentGroupByExternalIdAsync(unique, cancellationToken).ConfigureAwait(false);
		_ = await store.GetAssignmentGroupByNameAsync(unique, cancellationToken).ConfigureAwait(false);
		_ = await store.GetActiveAssignmentGroupsAsync(cancellationToken).ConfigureAwait(false);
		Assert.True(await store.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { Id = groupId, Description = "Grants" }, cancellationToken).ConfigureAwait(false));

		DateTime now = DateTime.UtcNow;
		Guid userId = Guid.NewGuid();
		Guid shiftId = await store.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest { AssignmentGroupId = groupId, UserId = userId, StartTime = now.AddHours(-1), EndTime = now.AddHours(1) },
			cancellationToken).ConfigureAwait(false);
		_ = await store.GetShiftRosterByIdAsync(shiftId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetShiftRostersByAssignmentGroupAsync(groupId, now.AddDays(-1), now.AddDays(1), cancellationToken).ConfigureAwait(false);
		_ = await store.GetShiftRostersByUserAsync(userId, now.AddDays(-1), now.AddDays(1), cancellationToken).ConfigureAwait(false);
		_ = await store.GetCurrentShiftsForGroupAsync(groupId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetFutureShiftsForGroupAsync(groupId, now.AddDays(1), cancellationToken).ConfigureAwait(false);
		Assert.True(await store.UpdateShiftRosterAsync(new ShiftRosterUpdateRequest { Id = shiftId, Priority = 1 }, cancellationToken).ConfigureAwait(false));

		// Both kinds of target, so the escalation trigger reads both tables it checks against.
		Guid targetGroupId = await store.CreateGroupAsync(new GroupCreateRequest { Name = $"target-{unique}" }, cancellationToken).ConfigureAwait(false);
		Guid matrixId = await store.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = groupId, Level = 1, Action = EscalationAction.Reassign, TargetGroupId = groupId },
			cancellationToken).ConfigureAwait(false);
		_ = await store.GetEscalationMatrixByIdAsync(matrixId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetActiveEscalationMatricesAsync(cancellationToken).ConfigureAwait(false);
		_ = await store.GetEscalationMatricesByAssignmentGroupIdAsync(groupId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetFirstLevelEscalationMatrixAsync(groupId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetNextEscalationMatrixAsync(groupId, currentLevel: 0, cancellationToken).ConfigureAwait(false);
		Assert.True(await store.UpdateEscalationMatrixAsync(
			new EscalationMatrixUpdateRequest { Id = matrixId, Action = EscalationAction.Notify, TargetGroupId = targetGroupId, NotificationType = NotificationType.Email },
			cancellationToken).ConfigureAwait(false));

		Assert.True(await store.DeactivateEscalationMatrixAsync(matrixId, cancellationToken).ConfigureAwait(false));
		Assert.True(await store.DeleteEscalationMatrixAsync(matrixId, cancellationToken).ConfigureAwait(false));
		Assert.True(await store.DeleteShiftRosterAsync(shiftId, cancellationToken).ConfigureAwait(false));
		Assert.True(await store.DeactivateAssignmentGroupAsync(groupId, cancellationToken).ConfigureAwait(false));
		Assert.True(await store.DeleteAssignmentGroupAsync(groupId, cancellationToken).ConfigureAwait(false));
		Assert.True(await store.DeleteGroupAsync(targetGroupId, cancellationToken).ConfigureAwait(false));
	}

	private static async Task UseAutomationRulesAsync(IOpsRotaPlusDataOperations store, CancellationToken cancellationToken)
	{
		Guid ruleId = await store.CreateAutomationRuleAsync(
			new AutomationRuleCreateRequest
			{
				Tool = AutomationTool.Workflow,
				ToolConfig = new JsonObject { ["workflow_name"] = "grants", ["workflow_version"] = "1" },
				IsActive = false,
			},
			cancellationToken).ConfigureAwait(false);
		_ = await store.GetAutomationRuleByIdAsync(ruleId, cancellationToken).ConfigureAwait(false);
		_ = await store.GetActiveAutomationRulesAsync(cancellationToken).ConfigureAwait(false);
		_ = await store.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(false);
		Assert.True(await store.UpdateAutomationRuleAsync(new AutomationRuleUpdateRequest { Id = ruleId, Description = "Grants" }, cancellationToken).ConfigureAwait(false));
		_ = await store.DeactivateAutomationRuleAsync(ruleId, cancellationToken).ConfigureAwait(false);
		Assert.True(await store.DeleteAutomationRuleAsync(ruleId, cancellationToken).ConfigureAwait(false));
	}

	// Every member of the alert store. The rows stay: the store deletes no alert, so the group stays too.
	private static async Task UseAlertsAsync(IOpsRotaPlusDataOperations store, IOpsRotaPlusAlertStore alerts, CancellationToken cancellationToken)
	{
		string unique = $"grants-{Guid.NewGuid():N}";
		Guid groupId = await store.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = unique, GroupName = unique }, cancellationToken).ConfigureAwait(false);
		Guid userId = await store.CreateUserAsync(new UserCreateRequest { UserId = unique, Email = $"{unique}@example.test" }, cancellationToken).ConfigureAwait(false);
		DateTime now = DateTime.UtcNow;
		_ = await store.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest { AssignmentGroupId = groupId, UserId = userId, StartTime = now.AddHours(-1), EndTime = now.AddHours(1) },
			cancellationToken).ConfigureAwait(false);

		AlertOpenRequest request = new() { AssignmentGroupId = groupId, DedupKey = unique };
		AlertOpenResult opened = await alerts.CreateOrGetAsync(request, AlertSeverity.Low, cancellationToken).ConfigureAwait(false);
		Guid id = opened.Alert.Id;
		_ = await alerts.CreateOrGetAsync(request with { Severity = AlertSeverity.Critical }, AlertSeverity.Low, cancellationToken).ConfigureAwait(false);
		Assert.Equal(userId, await alerts.AssignOnCallAsync(id, groupId, 1, cancellationToken).ConfigureAwait(false));
		Assert.Equal(userId, await alerts.GetNextOnCallAsync(groupId, now, cancellationToken: cancellationToken).ConfigureAwait(false));
		Assert.True(await alerts.SetTicketReferenceAsync(id, "T-1", cancellationToken).ConfigureAwait(false));
		Assert.True(await alerts.SaveDeadlineAsync(id, 1, new AlertDeadline { ResolveBy = now }, cancellationToken).ConfigureAwait(false));
		Assert.True(await alerts.MarkDeadlineWarnedAsync(id, 1, now, cancellationToken).ConfigureAwait(false));
		_ = await alerts.AcknowledgeAsync(id, new AlertActor { Name = "grants" }, cancellationToken).ConfigureAwait(false);
		Assert.True(await alerts.ReopenForDeadlineAsync(id, 1, now, cancellationToken).ConfigureAwait(false));
		_ = await alerts.MarkUnacknowledgedAsync(id, 1, cancellationToken).ConfigureAwait(false);
		Assert.Equal(2, await alerts.StartNewRunAsync(id, 1, cancellationToken).ConfigureAwait(false));
		Assert.Equal(3, await alerts.ReassignAsync(id, groupId, 2, cancellationToken).ConfigureAwait(false));

		AlertNotificationKey key = new()
		{
			AlertId = id,
			Occurrence = new NotificationOccurrence { RunNumber = 3, PlanNumber = 1, Repeat = 1, Level = 1, Purpose = AlertNotificationPurpose.Page },
			UserId = userId,
			Channel = NotificationType.Email
		};
		Assert.True(await alerts.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(false));
		await alerts.CompleteNotificationAsync(key, cancellationToken).ConfigureAwait(false);
		Assert.Single(await alerts.GetNotifiedChannelsAsync(id, userId, cancellationToken).ConfigureAwait(false));
		Assert.Single(await alerts.ClaimAutomationRulesAsync(id, 3, [Guid.NewGuid()], cancellationToken).ConfigureAwait(false));
		await alerts.AppendEventAsync(new AlertEvent { AlertId = id, RunNumber = 3, Kind = AlertEventKind.Notified }, cancellationToken).ConfigureAwait(false);
		Assert.NotNull(await alerts.GetAsync(id, cancellationToken).ConfigureAwait(false));
		_ = await alerts.ResolveAsync(id, new AlertActor { Name = "grants" }, cancellationToken).ConfigureAwait(false);
	}

	// Every member of the intake, query and token contracts, with an audit actor as the API sets one.
	private static async Task UseIntakeAndTokensAsync(IOpsRotaPlusDataOperations store, ServiceProvider provider, CancellationToken cancellationToken)
	{
		using IDisposable actor = OpsRotaPlusAuditActor.Begin("grants");
		string unique = $"grants-{Guid.NewGuid():N}";
		Guid groupId = await store.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = unique, GroupName = unique }, cancellationToken).ConfigureAwait(false);
		Guid id = (await provider.GetRequiredService<IOpsRotaPlusAlertStore>()
			.CreateOrGetAsync(new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = unique }, AlertSeverity.Low, cancellationToken).ConfigureAwait(false)).Alert.Id;

		IOpsRotaPlusAlertIntakeStore intake = provider.GetRequiredService<IOpsRotaPlusAlertIntakeStore>();
		Assert.NotNull(await intake.FindOpenAsync(unique, cancellationToken).ConfigureAwait(false));
		Assert.Null(await intake.FindLastResolvedAsync(unique, cancellationToken).ConfigureAwait(false));
		Assert.True(await intake.UpdateDataAsync(id, new JsonObject(), new JsonObject { ["a"] = 1 }, cancellationToken).ConfigureAwait(false));

		IOpsRotaPlusAlertQueries queries = provider.GetRequiredService<IOpsRotaPlusAlertQueries>();
		Assert.Single((await queries.ListAsync(new AlertQuery { AssignmentGroupId = groupId }, cancellationToken).ConfigureAwait(false)).Alerts);
		Assert.NotNull(await queries.GetDetailsAsync(id, cancellationToken).ConfigureAwait(false));

		IOpsRotaPlusAcknowledgeTokenStore tokens = provider.GetRequiredService<IOpsRotaPlusAcknowledgeTokenStore>();
		byte[] hash = System.Security.Cryptography.SHA256.HashData(Guid.NewGuid().ToByteArray());
		await tokens.CreateAsync(new AcknowledgeTokenCreateRequest { TokenHash = hash, AlertId = id, UserId = Guid.NewGuid(), ExpiresAt = DateTime.UtcNow.AddHours(1) }, cancellationToken).ConfigureAwait(false);
		Assert.NotNull(await tokens.FindAsync(hash, cancellationToken).ConfigureAwait(false));
		Assert.NotNull(await tokens.ConsumeAsync(hash, cancellationToken).ConfigureAwait(false));
	}

	private static async Task UseSlaTargetsAsync(IOpsRotaPlusDataOperations store, IOpsRotaPlusSlaStore targets, CancellationToken cancellationToken)
	{
		string unique = $"grants-{Guid.NewGuid():N}";
		Guid groupId = await store.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = unique, GroupName = unique }, cancellationToken).ConfigureAwait(false);

		Guid id = await targets.CreateAsync(new SlaTargetCreateRequest { AssignmentGroupId = groupId, Severity = AlertSeverity.High, ResolveMinutes = 60 }, cancellationToken).ConfigureAwait(false);
		Assert.NotNull(await targets.GetAsync(id, cancellationToken).ConfigureAwait(false));
		Assert.NotNull(await targets.FindActiveAsync(groupId, AlertSeverity.High, cancellationToken).ConfigureAwait(false));
		Assert.Single(await targets.ListAsync(groupId, cancellationToken).ConfigureAwait(false));
		Assert.True(await targets.UpdateAsync(new SlaTargetUpdateRequest { Id = id, ResolveMinutes = 30 }, cancellationToken).ConfigureAwait(false));
		Assert.True(await targets.DeleteAsync(id, cancellationToken).ConfigureAwait(false));
	}

	// Every member of the override and calendar feed contracts, with an audit actor as the API sets one.
	private static async Task UseOverridesAndFeedsAsync(IOpsRotaPlusDataOperations store, ServiceProvider provider, CancellationToken cancellationToken)
	{
		using IDisposable actor = OpsRotaPlusAuditActor.Begin("grants");
		string unique = $"grants-{Guid.NewGuid():N}";
		Guid groupId = await store.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = unique, GroupName = unique }, cancellationToken).ConfigureAwait(false);
		Guid userId = await store.CreateUserAsync(new UserCreateRequest { UserId = unique, Email = $"{unique}@example.test" }, cancellationToken).ConfigureAwait(false);
		DateTime now = DateTime.UtcNow;

		IOpsRotaPlusOverrideStore overrides = provider.GetRequiredService<IOpsRotaPlusOverrideStore>();
		Guid id = await overrides.CreateAsync(
			new OnCallOverrideCreateRequest { AssignmentGroupId = groupId, UserId = userId, StartTime = now.AddHours(-1), EndTime = now.AddHours(1) },
			cancellationToken).ConfigureAwait(false);
		Assert.NotNull(await overrides.GetAsync(id, cancellationToken).ConfigureAwait(false));
		Assert.Single(await overrides.ListAsync(now, now.AddHours(1), groupId, cancellationToken: cancellationToken).ConfigureAwait(false));
		Assert.Equal([userId], await overrides.GetOnCallAsync(groupId, now, cancellationToken).ConfigureAwait(false));
		Assert.True(await overrides.MarkNotifiedAsync(id, cancellationToken).ConfigureAwait(false));
		Assert.True(await overrides.CancelAsync(id, cancellationToken).ConfigureAwait(false));

		IOpsRotaPlusCalendarFeedStore feeds = provider.GetRequiredService<IOpsRotaPlusCalendarFeedStore>();
		byte[] hash = System.Security.Cryptography.SHA256.HashData(Guid.NewGuid().ToByteArray());
		Guid feedId = await feeds.CreateAsync(new CalendarFeedCreateRequest { TokenHash = hash, SubjectKind = CalendarFeedSubjectKind.User, SubjectId = userId }, cancellationToken).ConfigureAwait(false);
		Assert.NotNull(await feeds.FindByHashAsync(hash, cancellationToken).ConfigureAwait(false));
		Assert.NotNull(await feeds.GetAsync(feedId, cancellationToken).ConfigureAwait(false));
		Assert.Single(await feeds.ListAsync("grants", cancellationToken).ConfigureAwait(false), feed => feed.Id == feedId);
		Assert.True(await feeds.RevokeAsync(feedId, cancellationToken).ConfigureAwait(false));
	}

	/// <summary>Creates a login of its own, applies the documented grants to it and connects as it.</summary>
	private async Task<NpgsqlDataSource> CreateApplicationDataSourceAsync(CancellationToken cancellationToken)
	{
		string role = $"app_role_{Guid.NewGuid():N}";
		string password = Guid.NewGuid().ToString("N");
		await ExecuteAsync(fixture.DataSource, $"CREATE ROLE {role} LOGIN PASSWORD '{password}'", cancellationToken).ConfigureAwait(false);
		foreach (string grant in _documentedGrants)
		{
			await ExecuteAsync(fixture.DataSource, grant.Replace("app_role", role, StringComparison.Ordinal), cancellationToken).ConfigureAwait(false);
		}

		NpgsqlConnectionStringBuilder connectionString = new(fixture.ConnectionString) { Username = role, Password = password };
		return new NpgsqlDataSourceBuilder(connectionString.ConnectionString).Build();
	}

	private static async Task ExecuteAsync(NpgsqlDataSource dataSource, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
