// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves an update sets an optional column to no value through its clear flag, while a <see langword="null"/> property
/// keeps the stored value.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container: the statement and the escalation target check constraint decide the outcome. Every
/// test builds its own rows, so the tests do not interfere with each other.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class UpdateClearTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateUserAsync_ClearsTheNameAndThePhoneOnlyWhenAsked()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string marker = Unique();
		Guid id = await dataOperations.CreateUserAsync(
			new UserCreateRequest { UserId = marker, Email = $"{marker}@example.com", FullName = "A Name", Phone = "+15550100" },
			cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = id, Email = $"new-{marker}@example.com" }, cancellationToken).ConfigureAwait(true));
		User? kept = await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true);
		Assert.True(await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = id, ClearFullName = true, ClearPhone = true }, cancellationToken).ConfigureAwait(true));
		User? cleared = await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.Equal("A Name", kept?.FullName);
		Assert.Equal("+15550100", kept?.Phone);
		Assert.NotNull(cleared);
		Assert.Null(cleared.FullName);
		Assert.Null(cleared.Phone);
		Assert.Equal($"new-{marker}@example.com", cleared.Email);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateGroupAndAssignmentGroup_ClearTheDescriptionOnlyWhenAsked()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string marker = Unique();
		Guid groupId = await dataOperations.CreateGroupAsync(new GroupCreateRequest { Name = marker, Description = "Group" }, cancellationToken).ConfigureAwait(true);
		Guid assignmentGroupId = await dataOperations.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = marker, GroupName = marker, Description = "Assignment" },
			cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.UpdateGroupAsync(new GroupUpdateRequest { Id = groupId, IsActive = true }, cancellationToken).ConfigureAwait(true));
		Assert.True(await dataOperations.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { Id = assignmentGroupId, LastRrIndex = 1 }, cancellationToken).ConfigureAwait(true));
		Assert.Equal("Group", (await dataOperations.GetGroupByIdAsync(groupId, cancellationToken).ConfigureAwait(true))?.Description);
		Assert.Equal("Assignment", (await dataOperations.GetAssignmentGroupByIdAsync(assignmentGroupId, cancellationToken).ConfigureAwait(true))?.Description);
		Assert.True(await dataOperations.UpdateGroupAsync(new GroupUpdateRequest { Id = groupId, ClearDescription = true }, cancellationToken).ConfigureAwait(true));
		Assert.True(await dataOperations.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { Id = assignmentGroupId, ClearDescription = true }, cancellationToken).ConfigureAwait(true));

		Group? group = await dataOperations.GetGroupByIdAsync(groupId, cancellationToken).ConfigureAwait(true);
		AssignmentGroup? assignmentGroup = await dataOperations.GetAssignmentGroupByIdAsync(assignmentGroupId, cancellationToken).ConfigureAwait(true);
		Assert.NotNull(group);
		Assert.Null(group.Description);
		Assert.NotNull(assignmentGroup);
		Assert.Null(assignmentGroup.Description);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateEscalationMatrixAsync_MovesARowBetweenAUserAndAGroupTarget()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string marker = Unique();
		Guid userId = Guid.NewGuid();
		Guid groupId = await dataOperations.CreateGroupAsync(new GroupCreateRequest { Name = marker }, cancellationToken).ConfigureAwait(true);
		Guid assignmentGroupId = await dataOperations.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = marker, GroupName = marker },
			cancellationToken).ConfigureAwait(true);
		Guid id = await dataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = assignmentGroupId, TargetUserId = userId, NotificationType = NotificationType.Sms },
			cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.UpdateEscalationMatrixAsync(
			new EscalationMatrixUpdateRequest { Id = id, ClearTargetUserId = true, TargetGroupId = groupId },
			cancellationToken).ConfigureAwait(true));
		EscalationMatrix? toGroup = await dataOperations.GetEscalationMatrixByIdAsync(id, cancellationToken).ConfigureAwait(true);
		Assert.True(await dataOperations.UpdateEscalationMatrixAsync(
			new EscalationMatrixUpdateRequest { Id = id, ClearTargetGroupId = true, TargetUserId = userId },
			cancellationToken).ConfigureAwait(true));
		EscalationMatrix? toUser = await dataOperations.GetEscalationMatrixByIdAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(toGroup);
		Assert.Null(toGroup.TargetUserId);
		Assert.Equal(groupId, toGroup.TargetGroupId);
		Assert.Equal(NotificationType.Sms, toGroup.NotificationType);
		Assert.NotNull(toUser);
		Assert.Equal(userId, toUser.TargetUserId);
		Assert.Null(toUser.TargetGroupId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateEscalationMatrixAsync_ClearsTheNotificationType()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string marker = Unique();
		Guid assignmentGroupId = await dataOperations.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = marker, GroupName = marker },
			cancellationToken).ConfigureAwait(true);
		Guid id = await dataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = assignmentGroupId, Action = EscalationAction.Reassign, TargetGroupId = assignmentGroupId, NotificationType = NotificationType.Email },
			cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.UpdateEscalationMatrixAsync(new EscalationMatrixUpdateRequest { Id = id, ClearNotificationType = true }, cancellationToken).ConfigureAwait(true));
		EscalationMatrix? stored = await dataOperations.GetEscalationMatrixByIdAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(stored);
		Assert.Null(stored.NotificationType);
		Assert.Equal(assignmentGroupId, stored.TargetGroupId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateAutomationRuleAsync_ClearsTheDescriptionAndInvalidatesTheCache()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid id = await dataOperations.CreateAutomationRuleAsync(
			new AutomationRuleCreateRequest { Description = "Before", Tool = AutomationTool.Ansible, ToolConfig = JsonNode.Parse("""{"job_template_id":1}""")! },
			cancellationToken).ConfigureAwait(true);
		IReadOnlyList<AutomationRule> primed = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.UpdateAutomationRuleAsync(new AutomationRuleUpdateRequest { Id = id, ClearDescription = true }, cancellationToken).ConfigureAwait(true));
		IReadOnlyList<AutomationRule> reloaded = await dataOperations.GetActiveAutomationRulesCachedAsync(cancellationToken).ConfigureAwait(true);

		Assert.Equal("Before", Assert.Single(primed, rule => rule.Id == id).Description);
		Assert.Null(Assert.Single(reloaded, rule => rule.Id == id).Description);
	}

	[Theory]
	[InlineData("FullName")]
	[InlineData("Phone")]
	[InlineData("GroupDescription")]
	[InlineData("AssignmentGroupDescription")]
	[InlineData("RuleDescription")]
	[InlineData("TargetUserId")]
	[InlineData("TargetGroupId")]
	[InlineData("NotificationType")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Update_WithAValueAndItsClearFlag_Throws(string field)
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid id = Guid.NewGuid();
		Func<Task<bool>> update = field switch
		{
			"FullName" => () => dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = id, FullName = "x", ClearFullName = true }, cancellationToken),
			"Phone" => () => dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = id, Phone = "x", ClearPhone = true }, cancellationToken),
			"GroupDescription" => () => dataOperations.UpdateGroupAsync(new GroupUpdateRequest { Id = id, Description = "x", ClearDescription = true }, cancellationToken),
			"AssignmentGroupDescription" => () => dataOperations.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { Id = id, Description = "x", ClearDescription = true }, cancellationToken),
			"RuleDescription" => () => dataOperations.UpdateAutomationRuleAsync(new AutomationRuleUpdateRequest { Id = id, Description = "x", ClearDescription = true }, cancellationToken),
			"TargetUserId" => () => dataOperations.UpdateEscalationMatrixAsync(new EscalationMatrixUpdateRequest { Id = id, TargetUserId = id, ClearTargetUserId = true }, cancellationToken),
			"TargetGroupId" => () => dataOperations.UpdateEscalationMatrixAsync(new EscalationMatrixUpdateRequest { Id = id, TargetGroupId = id, ClearTargetGroupId = true }, cancellationToken),
			_ => () => dataOperations.UpdateEscalationMatrixAsync(new EscalationMatrixUpdateRequest { Id = id, NotificationType = NotificationType.Sms, ClearNotificationType = true }, cancellationToken),
		};

		_ = await Assert.ThrowsAsync<ArgumentException>(update).ConfigureAwait(true);
	}

	private static string Unique() => $"clear-{Guid.NewGuid():N}";

	private IOpsRotaPlusDataOperations CreateDataOperations()
	{
		ServiceCollection services = [];
		services.AddSingleton(fixture.DataSource);
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddOpsRotaPlusPostgreSQL();

		return services.BuildServiceProvider().GetRequiredService<IOpsRotaPlusDataOperations>();
	}
}
