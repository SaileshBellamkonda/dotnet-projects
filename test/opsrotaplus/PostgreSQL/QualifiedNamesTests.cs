// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves every member of <see cref="IOpsRotaPlusDataOperations"/> works on a data source built from the connection
/// string alone, so no statement depends on a search path.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container: an unqualified table name is only rejected by the server (SQLSTATE 42P01). Every
/// test builds its own rows, so the tests do not interfere with each other.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class QualifiedNamesTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateAndRead_WithNoSearchPath_Succeed()
	{
		Assert.Null(new NpgsqlConnectionStringBuilder(fixture.ConnectionString).SearchPath);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = new NpgsqlDataSourceBuilder(fixture.ConnectionString).Build();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);

			Rows rows = await CreateRowsAsync(dataOperations, cancellationToken).ConfigureAwait(true);

			Assert.NotNull(await dataOperations.GetUserByIdAsync(rows.UserId, cancellationToken).ConfigureAwait(true));
			Assert.NotNull(await dataOperations.GetGroupByIdAsync(rows.GroupId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.IsUserInGroupAsync(rows.UserId, rows.GroupId, cancellationToken).ConfigureAwait(true));
			Assert.NotNull(await dataOperations.GetAssignmentGroupByIdAsync(rows.AssignmentGroupId, cancellationToken).ConfigureAwait(true));
			Assert.NotNull(await dataOperations.GetShiftRosterByIdAsync(rows.ShiftId, cancellationToken).ConfigureAwait(true));
			Assert.NotNull(await dataOperations.GetEscalationMatrixByIdAsync(rows.MatrixId, cancellationToken).ConfigureAwait(true));
			Assert.NotNull(await dataOperations.GetAutomationRuleByIdAsync(rows.RuleId, cancellationToken).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueriesUpdatesAndRemovals_WithNoSearchPath_Succeed()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = new NpgsqlDataSourceBuilder(fixture.ConnectionString).Build();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);
			Rows rows = await CreateRowsAsync(dataOperations, cancellationToken).ConfigureAwait(true);
			DateTime from = DateTime.UtcNow.AddDays(-1);
			DateTime to = DateTime.UtcNow.AddDays(30);

			Assert.NotNull(await dataOperations.GetUserByExternalIdAsync(rows.Marker, cancellationToken).ConfigureAwait(true));
			Assert.Contains(rows.UserId, await dataOperations.GetActiveUserIdsAsync(cancellationToken).ConfigureAwait(true));
			Assert.Contains(await dataOperations.GetActiveUsersAsync(cancellationToken).ConfigureAwait(true), user => user.Id == rows.UserId);
			Assert.Single(await dataOperations.GetUsersByIdsAsync([rows.UserId], cancellationToken).ConfigureAwait(true));
			Assert.NotNull(await dataOperations.GetGroupByNameAsync(rows.Marker, cancellationToken).ConfigureAwait(true));
			Assert.Contains(rows.GroupId, await dataOperations.GetActiveGroupIdsAsync(cancellationToken).ConfigureAwait(true));
			Assert.Contains(await dataOperations.GetActiveGroupsAsync(cancellationToken).ConfigureAwait(true), group => group.Id == rows.GroupId);
			Assert.Single(await dataOperations.GetActiveUsersInGroupAsync(rows.GroupId, cancellationToken).ConfigureAwait(true));
			Assert.Single(await dataOperations.GetActiveGroupsForUserAsync(rows.UserId, cancellationToken).ConfigureAwait(true));
			Assert.NotNull(await dataOperations.GetAssignmentGroupByExternalIdAsync(rows.Marker, cancellationToken).ConfigureAwait(true));
			Assert.NotNull(await dataOperations.GetAssignmentGroupByNameAsync(rows.Marker, cancellationToken).ConfigureAwait(true));
			Assert.Contains(await dataOperations.GetActiveAssignmentGroupsAsync(cancellationToken).ConfigureAwait(true), group => group.Id == rows.AssignmentGroupId);
			Assert.Single(await dataOperations.GetShiftRostersByAssignmentGroupAsync(rows.AssignmentGroupId, from, to, cancellationToken).ConfigureAwait(true));
			Assert.Single(await dataOperations.GetShiftRostersByUserAsync(rows.UserId, from, to, cancellationToken).ConfigureAwait(true));
			Assert.Empty(await dataOperations.GetCurrentShiftsForGroupAsync(rows.AssignmentGroupId, cancellationToken).ConfigureAwait(true));
			Assert.Single(await dataOperations.GetFutureShiftsForGroupAsync(rows.AssignmentGroupId, to, cancellationToken).ConfigureAwait(true));
			Assert.Contains(await dataOperations.GetActiveEscalationMatricesAsync(cancellationToken).ConfigureAwait(true), matrix => matrix.Id == rows.MatrixId);
			Assert.Single(await dataOperations.GetEscalationMatricesByAssignmentGroupIdAsync(rows.AssignmentGroupId, cancellationToken).ConfigureAwait(true));
			Assert.NotNull(await dataOperations.GetFirstLevelEscalationMatrixAsync(rows.AssignmentGroupId, cancellationToken).ConfigureAwait(true));
			Assert.Null(await dataOperations.GetNextEscalationMatrixAsync(rows.AssignmentGroupId, 1, cancellationToken).ConfigureAwait(true));
			Assert.Contains(await dataOperations.GetActiveAutomationRulesAsync(cancellationToken).ConfigureAwait(true), rule => rule.Id == rows.RuleId);

			Assert.True(await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = rows.UserId, FullName = "Renamed" }, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.UpdateGroupAsync(new GroupUpdateRequest { Id = rows.GroupId, Description = "Changed" }, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { Id = rows.AssignmentGroupId, Description = "Changed" }, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.UpdateShiftRosterAsync(new ShiftRosterUpdateRequest { Id = rows.ShiftId, Priority = 5 }, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.UpdateEscalationMatrixAsync(new EscalationMatrixUpdateRequest { Id = rows.MatrixId, DelaySeconds = 60 }, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.UpdateAutomationRuleAsync(new AutomationRuleUpdateRequest { Id = rows.RuleId, Order = 3 }, cancellationToken).ConfigureAwait(true));

			Assert.True(await dataOperations.DeactivateAutomationRuleAsync(rows.RuleId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeactivateEscalationMatrixAsync(rows.MatrixId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeactivateAssignmentGroupAsync(rows.AssignmentGroupId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeactivateUserAsync(rows.UserId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeactivateGroupAsync(rows.GroupId, cancellationToken).ConfigureAwait(true));

			Assert.True(await dataOperations.RemoveUserFromGroupAsync(rows.UserId, rows.GroupId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeleteAutomationRuleAsync(rows.RuleId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeleteEscalationMatrixAsync(rows.MatrixId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeleteShiftRosterAsync(rows.ShiftId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeleteAssignmentGroupAsync(rows.AssignmentGroupId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeleteGroupAsync(rows.GroupId, cancellationToken).ConfigureAwait(true));
			Assert.True(await dataOperations.DeleteUserAsync(rows.UserId, cancellationToken).ConfigureAwait(true));
		}
	}

	/// <summary>Creates one row of every kind. The marker is the external identifier and name of the rows that have one.</summary>
	private static async Task<Rows> CreateRowsAsync(IOpsRotaPlusDataOperations dataOperations, CancellationToken cancellationToken)
	{
		string marker = $"qualified-{Guid.NewGuid():N}";
		Guid userId = await dataOperations.CreateUserAsync(
			new UserCreateRequest { UserId = marker, Email = $"{marker}@example.com" },
			cancellationToken).ConfigureAwait(false);
		Guid groupId = await dataOperations.CreateGroupAsync(new GroupCreateRequest { Name = marker }, cancellationToken).ConfigureAwait(false);
		Assert.True(await dataOperations.AddUserToGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(false));
		Guid assignmentGroupId = await dataOperations.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = marker, GroupName = marker },
			cancellationToken).ConfigureAwait(false);
		Guid shiftId = await dataOperations.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest { AssignmentGroupId = assignmentGroupId, UserId = userId, StartTime = DateTime.UtcNow.AddDays(1), EndTime = DateTime.UtcNow.AddDays(2) },
			cancellationToken).ConfigureAwait(false);
		Guid matrixId = await dataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = assignmentGroupId, TargetGroupId = groupId, NotificationType = NotificationType.Email },
			cancellationToken).ConfigureAwait(false);
		Guid ruleId = await dataOperations.CreateAutomationRuleAsync(
			new AutomationRuleCreateRequest { Tool = AutomationTool.Ansible, ToolConfig = JsonNode.Parse("""{"job_template_id":1}""")! },
			cancellationToken).ConfigureAwait(false);

		return new Rows(marker, userId, groupId, assignmentGroupId, shiftId, matrixId, ruleId);
	}

	private static IOpsRotaPlusDataOperations CreateDataOperations(NpgsqlDataSource dataSource)
	{
		ServiceCollection services = [];
		services.AddSingleton(dataSource);
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddOpsRotaPlusPostgreSQL();

		return services.BuildServiceProvider().GetRequiredService<IOpsRotaPlusDataOperations>();
	}

	private sealed record Rows(string Marker, Guid UserId, Guid GroupId, Guid AssignmentGroupId, Guid ShiftId, Guid MatrixId, Guid RuleId);
}
