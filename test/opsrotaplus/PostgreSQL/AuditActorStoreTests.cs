// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves that every write of the rota stores inside an <see cref="OpsRotaPlusAuditActor"/> scope names that actor, and
/// that no connection keeps it afterwards.
/// </summary>
/// <remarks>
/// A test database of its own has a trigger of the test on every table of the two schemas, which records what
/// <c>core.get_actor()</c> answers in the writing transaction. That covers deletes, which leave no row to read.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is a fixed literal of this class.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditActorStoreTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	private const string ACTOR = "jane@example.test";

	private const string RECORDER = """
		CREATE TABLE public.writes (table_name TEXT NOT NULL, operation TEXT NOT NULL, actor TEXT NOT NULL);
		-- Definer, because the procedure of the store writes as the owner role.
		CREATE FUNCTION public.record_write() RETURNS TRIGGER LANGUAGE plpgsql SECURITY DEFINER AS $BODY$
		BEGIN
			INSERT INTO public.writes VALUES (TG_TABLE_NAME, TG_OP, core.get_actor());
			RETURN NULL;
		END
		$BODY$;
		DO $BODY$
		DECLARE
			v_table REGCLASS;
		BEGIN
			FOR v_table IN
				SELECT format('%I.%I', schemaname, tablename)::REGCLASS
				FROM pg_tables
				WHERE schemaname = 'opsrotaplus' OR (schemaname = 'core' AND tablename IN ('users', 'groups', 'group_members'))
			LOOP
				EXECUTE format('CREATE TRIGGER tr_record_write AFTER INSERT OR UPDATE OR DELETE ON %s FOR EACH ROW EXECUTE FUNCTION public.record_write()', v_table);
			END LOOP;
		END
		$BODY$;
		""";

	// Every write the stores below make, and nothing they do not.
	private static readonly string[] _expectedWrites =
	[
		"alert_automations INSERT",
		"alert_events INSERT",
		"ack_tokens INSERT",
		"ack_tokens UPDATE",
		"alerts INSERT",
		"alerts UPDATE",
		"assignment_groups DELETE",
		"assignment_groups INSERT",
		"assignment_groups UPDATE",
		"automation_rules DELETE",
		"automation_rules INSERT",
		"automation_rules UPDATE",
		"escalation_matrix DELETE",
		"escalation_matrix INSERT",
		"escalation_matrix UPDATE",
		"group_members DELETE",
		"group_members INSERT",
		"groups DELETE",
		"groups INSERT",
		"groups UPDATE",
		"notifications INSERT",
		"notifications UPDATE",
		"shift_roster DELETE",
		"shift_roster INSERT",
		"shift_roster UPDATE",
		"sla_targets DELETE",
		"sla_targets INSERT",
		"sla_targets UPDATE",
		"users DELETE",
		"users INSERT",
		"users UPDATE",
	];

	[Fact]
	public async Task EveryStoreWrite_InsideAScope_RecordsTheActor()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateDatabaseAsync(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			using (OpsRotaPlusAuditActor.Begin(ACTOR))
			{
				await WriteEverythingAsync(database.DataSource, cancellationToken).ConfigureAwait(true);
			}

			Assert.Equal(
				_expectedWrites.Order(StringComparer.Ordinal),
				(await ReadAsync(database, "SELECT DISTINCT table_name || ' ' || operation FROM public.writes", cancellationToken).ConfigureAwait(true)).Order(StringComparer.Ordinal));
			Assert.Empty(await ReadAsync(database, $"SELECT table_name || ' ' || operation || ' ' || actor FROM public.writes WHERE actor <> '{ACTOR}'", cancellationToken).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task AStoreWrite_InsideAScope_NamesTheActorInTheAuditColumns()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateDatabaseAsync(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			ServiceProvider provider = Services(database.DataSource);
			await using (provider.ConfigureAwait(true))
			{
				IOpsRotaPlusDataOperations store = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
				Guid groupId = await store.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = "audit", GroupName = "Audit" }, cancellationToken).ConfigureAwait(true);
				using (OpsRotaPlusAuditActor.Begin(ACTOR))
				{
					Assert.True(await store.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { Id = groupId, Description = "changed" }, cancellationToken).ConfigureAwait(true));
				}

				Assert.Equal(
					["postgres", ACTOR],
					await ReadAsync(database, "SELECT unnest(ARRAY[created_by, updated_by]) FROM opsrotaplus.assignment_groups", cancellationToken).ConfigureAwait(true));
			}
		}
	}

	[Fact]
	public async Task AStoreWrite_AfterAScope_RecordsTheLoginOnTheSameConnection()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateDatabaseAsync(cancellationToken).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			// One connection, so the write without a scope gets the connection the scoped one used.
			NpgsqlDataSource dataSource = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
			{
				Database = database.DataSource.CreateConnection().Database,
				MaxPoolSize = 1,
				NoResetOnClose = true,
			}.ConnectionString);
			await using (dataSource.ConfigureAwait(true))
			{
				ServiceProvider provider = Services(dataSource);
				await using (provider.ConfigureAwait(true))
				{
					IOpsRotaPlusDataOperations store = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
					using (OpsRotaPlusAuditActor.Begin(ACTOR))
					{
						_ = await store.CreateGroupAsync(new GroupCreateRequest { Name = "scoped" }, cancellationToken).ConfigureAwait(true);
					}

					_ = await store.CreateGroupAsync(new GroupCreateRequest { Name = "unscoped" }, cancellationToken).ConfigureAwait(true);
				}
			}

			Assert.Equal(
				["scoped " + ACTOR, "unscoped postgres"],
				await ReadAsync(database, "SELECT name || ' ' || created_by FROM core.groups ORDER BY name", cancellationToken).ConfigureAwait(true));
		}
	}

	private static async Task WriteEverythingAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
	{
		ServiceProvider provider = Services(dataSource);
		await using (provider.ConfigureAwait(false))
		{
			IOpsRotaPlusDataOperations store = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
			Guid userId = await store.CreateUserAsync(new UserCreateRequest { UserId = "u1", Email = "u1@example.test" }, cancellationToken).ConfigureAwait(false);
			_ = await store.UpdateUserAsync(new UserUpdateRequest { Id = userId, FullName = "One" }, cancellationToken).ConfigureAwait(false);
			Guid groupId = await store.CreateGroupAsync(new GroupCreateRequest { Name = "g1" }, cancellationToken).ConfigureAwait(false);
			_ = await store.UpdateGroupAsync(new GroupUpdateRequest { Id = groupId, Description = "d" }, cancellationToken).ConfigureAwait(false);
			_ = await store.AddUserToGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(false);
			_ = await store.RemoveUserFromGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(false);

			Guid teamId = await store.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = "team", GroupName = "Team" }, cancellationToken).ConfigureAwait(false);
			_ = await store.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { Id = teamId, Description = "d" }, cancellationToken).ConfigureAwait(false);
			DateTime now = DateTime.UtcNow;
			Guid shiftId = await store.CreateShiftRosterAsync(
				new ShiftRosterCreateRequest { AssignmentGroupId = teamId, UserId = userId, StartTime = now.AddHours(-1), EndTime = now.AddHours(1) },
				cancellationToken).ConfigureAwait(false);
			_ = await store.UpdateShiftRosterAsync(new ShiftRosterUpdateRequest { Id = shiftId, Priority = 1 }, cancellationToken).ConfigureAwait(false);
			Guid matrixId = await store.CreateEscalationMatrixAsync(
				new EscalationMatrixCreateRequest { AssignmentGroupId = teamId, Level = 1, Action = EscalationAction.Reassign, TargetGroupId = teamId },
				cancellationToken).ConfigureAwait(false);
			_ = await store.UpdateEscalationMatrixAsync(
				new EscalationMatrixUpdateRequest { Id = matrixId, Action = EscalationAction.Notify, TargetGroupId = groupId, NotificationType = NotificationType.Email },
				cancellationToken).ConfigureAwait(false);
			Guid ruleId = await store.CreateAutomationRuleAsync(
				new AutomationRuleCreateRequest { Tool = AutomationTool.Workflow, ToolConfig = new JsonObject { ["workflow_name"] = "audit", ["workflow_version"] = "1" } },
				cancellationToken).ConfigureAwait(false);
			_ = await store.UpdateAutomationRuleAsync(new AutomationRuleUpdateRequest { Id = ruleId, Description = "d" }, cancellationToken).ConfigureAwait(false);

			IOpsRotaPlusSlaStore targets = provider.GetRequiredService<IOpsRotaPlusSlaStore>();
			Guid targetId = await targets.CreateAsync(new SlaTargetCreateRequest { AssignmentGroupId = teamId, Severity = AlertSeverity.High, ResolveMinutes = 60 }, cancellationToken).ConfigureAwait(false);
			_ = await targets.UpdateAsync(new SlaTargetUpdateRequest { Id = targetId, ResolveMinutes = 30 }, cancellationToken).ConfigureAwait(false);
			_ = await targets.DeleteAsync(targetId, cancellationToken).ConfigureAwait(false);

			await WriteAlertsAsync(provider, teamId, userId, ruleId, cancellationToken).ConfigureAwait(false);

			_ = await store.DeactivateAutomationRuleAsync(ruleId, cancellationToken).ConfigureAwait(false);
			_ = await store.DeleteAutomationRuleAsync(ruleId, cancellationToken).ConfigureAwait(false);
			_ = await store.DeactivateEscalationMatrixAsync(matrixId, cancellationToken).ConfigureAwait(false);
			_ = await store.DeleteEscalationMatrixAsync(matrixId, cancellationToken).ConfigureAwait(false);
			_ = await store.DeleteShiftRosterAsync(shiftId, cancellationToken).ConfigureAwait(false);
			Guid emptyTeamId = await store.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = "empty", GroupName = "Empty" }, cancellationToken).ConfigureAwait(false);
			_ = await store.DeactivateAssignmentGroupAsync(emptyTeamId, cancellationToken).ConfigureAwait(false);
			_ = await store.DeleteAssignmentGroupAsync(emptyTeamId, cancellationToken).ConfigureAwait(false);
			_ = await store.DeactivateUserAsync(userId, cancellationToken).ConfigureAwait(false);
			_ = await store.DeleteUserAsync(userId, cancellationToken).ConfigureAwait(false);
			_ = await store.DeactivateGroupAsync(groupId, cancellationToken).ConfigureAwait(false);
			_ = await store.DeleteGroupAsync(groupId, cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task WriteAlertsAsync(ServiceProvider provider, Guid teamId, Guid userId, Guid ruleId, CancellationToken cancellationToken)
	{
		IOpsRotaPlusAlertStore alerts = provider.GetRequiredService<IOpsRotaPlusAlertStore>();
		AlertOpenRequest request = new() { AssignmentGroupId = teamId, DedupKey = "audit" };
		Guid id = (await alerts.CreateOrGetAsync(request, AlertSeverity.Low, cancellationToken).ConfigureAwait(false)).Alert.Id;
		_ = await alerts.CreateOrGetAsync(request with { Severity = AlertSeverity.High }, AlertSeverity.Low, cancellationToken).ConfigureAwait(false);
		_ = await provider.GetRequiredService<IOpsRotaPlusAlertIntakeStore>().UpdateDataAsync(id, new JsonObject(), new JsonObject { ["a"] = 1 }, cancellationToken).ConfigureAwait(false);

		IOpsRotaPlusAcknowledgeTokenStore tokens = provider.GetRequiredService<IOpsRotaPlusAcknowledgeTokenStore>();
		byte[] hash = RandomNumberGenerator.GetBytes(IOpsRotaPlusAcknowledgeTokenStore.TokenHashLength);
		await tokens.CreateAsync(new AcknowledgeTokenCreateRequest { TokenHash = hash, AlertId = id, UserId = userId, ExpiresAt = DateTime.UtcNow.AddHours(1) }, cancellationToken).ConfigureAwait(false);
		_ = await tokens.ConsumeAsync(hash, cancellationToken).ConfigureAwait(false);

		// The procedure and the turn function write too.
		_ = await alerts.AssignOnCallAsync(id, teamId, 1, cancellationToken).ConfigureAwait(false);
		_ = await alerts.GetNextOnCallAsync(teamId, DateTime.UtcNow, cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await alerts.SetTicketReferenceAsync(id, "T-1", cancellationToken).ConfigureAwait(false);
		DateTime deadline = DateTime.UtcNow;
		_ = await alerts.SaveDeadlineAsync(id, 1, new AlertDeadline { ResolveBy = deadline }, cancellationToken).ConfigureAwait(false);
		_ = await alerts.MarkDeadlineWarnedAsync(id, 1, deadline, cancellationToken).ConfigureAwait(false);
		_ = await alerts.AcknowledgeAsync(id, new AlertActor { Name = "other" }, cancellationToken).ConfigureAwait(false);
		_ = await alerts.ReopenForDeadlineAsync(id, 1, deadline, cancellationToken).ConfigureAwait(false);
		_ = await alerts.MarkUnacknowledgedAsync(id, 1, cancellationToken).ConfigureAwait(false);
		_ = await alerts.StartNewRunAsync(id, 1, cancellationToken).ConfigureAwait(false);
		_ = await alerts.ReassignAsync(id, teamId, 2, cancellationToken).ConfigureAwait(false);
		AlertNotificationKey key = new()
		{
			AlertId = id,
			Occurrence = new NotificationOccurrence { RunNumber = 3, PlanNumber = 1, Repeat = 1, Level = 1, Purpose = AlertNotificationPurpose.Page },
			UserId = userId,
			Channel = NotificationType.Email
		};
		_ = await alerts.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(false);
		await alerts.CompleteNotificationAsync(key, cancellationToken).ConfigureAwait(false);
		_ = await alerts.ClaimAutomationRulesAsync(id, 3, [ruleId], cancellationToken).ConfigureAwait(false);
		await alerts.AppendEventAsync(new AlertEvent { AlertId = id, RunNumber = 3, Kind = AlertEventKind.Notified }, cancellationToken).ConfigureAwait(false);
		_ = await alerts.ResolveAsync(id, new AlertActor { Name = "other" }, cancellationToken).ConfigureAwait(false);
	}

	private static ServiceProvider Services(NpgsqlDataSource dataSource)
	{
		ServiceCollection services = [];
		services.AddSingleton(dataSource);
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddOpsRotaPlusPostgreSQL();

		return services.BuildServiceProvider();
	}

	private async Task<ScratchDatabase> CreateDatabaseAsync(CancellationToken cancellationToken)
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, cancellationToken).ConfigureAwait(false);
		foreach (string schema in new[] { "core", "opsrotaplus" })
		{
			foreach ((int _, string path) in SchemaScripts.List(schema))
			{
				await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
			}
		}

		await SchemaScripts.RunAsync(database.DataSource, RECORDER, cancellationToken).ConfigureAwait(false);

		return database;
	}

	private static async Task<List<string>> ReadAsync(ScratchDatabase database, string sql, CancellationToken cancellationToken)
	{
		List<string> values = [];
		NpgsqlCommand command = database.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					values.Add(reader.GetString(0));
				}
			}
		}

		return values;
	}
}
