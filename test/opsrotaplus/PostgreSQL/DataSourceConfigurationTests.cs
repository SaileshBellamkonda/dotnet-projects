// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves a plain data source, built from the connection string with no type-mapping opt-in, stores and reads back the
/// values the schema keeps as labels, and that the schema rejects a label it does not know.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container, shared with the other tests of the collection. Every test builds its own rows.
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is a fixed literal of this class; nothing is user input.")]
public sealed class DataSourceConfigurationTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EscalationMatrix_OnAPlainDataSource_RoundTrips()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = new NpgsqlDataSourceBuilder(fixture.ConnectionString).Build();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);
			Guid assignmentGroupId = await dataOperations.CreateAssignmentGroupAsync(
				new AssignmentGroupCreateRequest { GroupId = $"plain-{Guid.NewGuid():N}", GroupName = $"Plain data source {Guid.NewGuid():N}" },
				cancellationToken).ConfigureAwait(true);
			Guid matrixId = await dataOperations.CreateEscalationMatrixAsync(
				new EscalationMatrixCreateRequest { AssignmentGroupId = assignmentGroupId, Action = EscalationAction.Reassign, TargetGroupId = assignmentGroupId, NotificationType = NotificationType.PushNotification },
				cancellationToken).ConfigureAwait(true);

			EscalationMatrix? stored = await dataOperations.GetEscalationMatrixByIdAsync(matrixId, cancellationToken).ConfigureAwait(true);

			Assert.Equal(EscalationAction.Reassign, stored?.Action);
			Assert.Equal(NotificationType.PushNotification, stored?.NotificationType);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AutomationRule_OnAPlainDataSource_RoundTrips()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = new NpgsqlDataSourceBuilder(fixture.ConnectionString).Build();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);
			string description = $"plain-{Guid.NewGuid():N}";
			Guid ruleId = await dataOperations.CreateAutomationRuleAsync(
				new AutomationRuleCreateRequest
				{
					Description = description,
					Order = 7,
					Tool = AutomationTool.Ansible,
					ToolConfig = JsonNode.Parse("""{"job_template_id":42}""")!,
				},
				cancellationToken).ConfigureAwait(true);
			AutomationRule? created = await dataOperations.GetAutomationRuleByIdAsync(ruleId, cancellationToken).ConfigureAwait(true);

			bool updated = await dataOperations.UpdateAutomationRuleAsync(
				new AutomationRuleUpdateRequest
				{
					Id = ruleId,
					Order = 9,
					Tool = AutomationTool.Workflow,
					ToolConfig = JsonNode.Parse("""{"workflow_name":"test-workflow","workflow_version":"1.0"}""")!,
				},
				cancellationToken).ConfigureAwait(true);
			IReadOnlyList<AutomationRule> active = await dataOperations.GetActiveAutomationRulesAsync(cancellationToken).ConfigureAwait(true);

			Assert.Equal(AutomationTool.Ansible, created?.Tool);
			Assert.Equal(7, created?.Order);
			Assert.True(updated);
			AutomationRule changed = Assert.Single(active, rule => rule.Description == description);
			Assert.Equal(AutomationTool.Workflow, changed.Tool);
			Assert.Equal(9, changed.Order);
		}
	}

	[Theory]
	[InlineData("action", "chk_escalation_matrix_action_values")]
	[InlineData("notification_type", "chk_escalation_matrix_notification_type_values")]
	[InlineData("tool", "chk_automation_rules_tool_values")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Schema_RejectsAnUnknownLabel(string column, string constraintName)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid assignmentGroupId = await CreateDataOperations(fixture.DataSource).CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = $"label-{Guid.NewGuid():N}", GroupName = $"Unknown label {Guid.NewGuid():N}" },
			cancellationToken).ConfigureAwait(true);
		string sql = column switch
		{
			"action" => """
				INSERT INTO opsrotaplus.escalation_matrix (assignment_group_id, action, target_group_id)
				VALUES (@GROUP_ID, 'page', @GROUP_ID)
				""",
			"notification_type" => """
				INSERT INTO opsrotaplus.escalation_matrix (assignment_group_id, action, target_group_id, notification_type)
				VALUES (@GROUP_ID, 'reassign', @GROUP_ID, 'pager')
				""",
			_ => "INSERT INTO opsrotaplus.automation_rules (tool, tool_config) VALUES ('puppet', '{}')",
		};

		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(true))
		{
			command.Parameters.AddWithValue("@GROUP_ID", assignmentGroupId);

			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
				() => command.ExecuteNonQueryAsync(cancellationToken)).ConfigureAwait(true);

			Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
			Assert.Equal(constraintName, exception.ConstraintName);
		}
	}

	private static IOpsRotaPlusDataOperations CreateDataOperations(NpgsqlDataSource dataSource)
	{
		ServiceCollection services = [];
		services.AddSingleton(dataSource);
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddOpsRotaPlusPostgreSQL();

		return services.BuildServiceProvider().GetRequiredService<IOpsRotaPlusDataOperations>();
	}
}
