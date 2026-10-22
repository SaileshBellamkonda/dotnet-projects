// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Characterizes the escalation matrix reads and removals, and the automation rule read and deactivation, of <see cref="IOpsRotaPlusDataOperations"/>.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container. The tests state what the store does today, including the behaviour that looks odd, so that a change of
/// the data access code cannot alter it unnoticed. Every test creates its own rows with unique names and looks only at those.
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EscalationAndAutomationReadTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EscalationReads_ReturnTheRowsOfTheGroupByLevel_WithEveryColumn()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid userId = Guid.NewGuid();
		Guid second = await dataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = groupId, Level = 2, Action = EscalationAction.Reassign, TargetGroupId = groupId }, cancellationToken).ConfigureAwait(true);
		Guid first = await dataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest
			{
				AssignmentGroupId = groupId,
				Level = 1,
				DelaySeconds = 45,
				Action = EscalationAction.Notify,
				TargetUserId = userId,
				NotificationType = NotificationType.Sms,
				Conditions = new JsonObject { ["=="] = new JsonArray(1, 1) },
			},
			cancellationToken).ConfigureAwait(true);

		EscalationMatrix byId = (await dataOperations.GetEscalationMatrixByIdAsync(first, cancellationToken).ConfigureAwait(true))!;
		IReadOnlyList<EscalationMatrix> ofGroup = await dataOperations.GetEscalationMatricesByAssignmentGroupIdAsync(groupId, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<EscalationMatrix> active = await dataOperations.GetActiveEscalationMatricesAsync(cancellationToken).ConfigureAwait(true);

		Assert.Equal(groupId, byId.AssignmentGroupId);
		Assert.Equal(1, byId.Level);
		Assert.Equal(45, byId.DelaySeconds);
		Assert.Equal(userId, byId.TargetUserId);
		Assert.Null(byId.TargetGroupId);
		Assert.True(JsonNode.DeepEquals(new JsonObject { ["=="] = new JsonArray(1, 1) }, byId.Conditions));
		Assert.True(byId.IsActive);
		Assert.Equal([first, second], ofGroup.Select(matrix => matrix.Id));
		Assert.Equal([first, second], active.Where(matrix => matrix.AssignmentGroupId == groupId).Select(matrix => matrix.Id));
		AssertSameMatrix(byId, ofGroup[0]);
		AssertSameMatrix(byId, active.Single(matrix => matrix.Id == first));
		AssertSameMatrix(byId, await dataOperations.GetFirstLevelEscalationMatrixAsync(groupId, cancellationToken).ConfigureAwait(true));
		AssertSameMatrix(ofGroup[1], await dataOperations.GetNextEscalationMatrixAsync(groupId, 1, cancellationToken).ConfigureAwait(true));
		AssertSameMatrix(byId, await dataOperations.GetNextEscalationMatrixAsync(groupId, 0, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetNextEscalationMatrixAsync(groupId, 2, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeactivatedEscalationRows_LeaveTheActiveListAndTheReadsOfAGroup_ButNotTheReadById()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid first = await CreateMatrixAsync(dataOperations, groupId, level: 1, cancellationToken).ConfigureAwait(true);
		Guid second = await CreateMatrixAsync(dataOperations, groupId, level: 2, cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.DeactivateEscalationMatrixAsync(first, cancellationToken).ConfigureAwait(true));

		Assert.DoesNotContain(await dataOperations.GetActiveEscalationMatricesAsync(cancellationToken).ConfigureAwait(true), matrix => matrix.Id == first);
		Assert.False((await dataOperations.GetEscalationMatrixByIdAsync(first, cancellationToken).ConfigureAwait(true))!.IsActive);
		Assert.Equal(second, Assert.Single(await dataOperations.GetEscalationMatricesByAssignmentGroupIdAsync(groupId, cancellationToken).ConfigureAwait(true)).Id);
		Assert.Equal(second, (await dataOperations.GetFirstLevelEscalationMatrixAsync(groupId, cancellationToken).ConfigureAwait(true))?.Id);
		Assert.Equal(second, (await dataOperations.GetNextEscalationMatrixAsync(groupId, 0, cancellationToken).ConfigureAwait(true))?.Id);

		Assert.True(await dataOperations.DeactivateEscalationMatrixAsync(second, cancellationToken).ConfigureAwait(true));

		Assert.Empty(await dataOperations.GetEscalationMatricesByAssignmentGroupIdAsync(groupId, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetFirstLevelEscalationMatrixAsync(groupId, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetNextEscalationMatrixAsync(groupId, 1, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteEscalationMatrixAsync_RemovesTheRow_AndEmptyIdentifiersAreRefused()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid id = await CreateMatrixAsync(dataOperations, groupId, level: 1, cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.DeleteEscalationMatrixAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeleteEscalationMatrixAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeactivateEscalationMatrixAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetEscalationMatrixByIdAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.Empty(await dataOperations.GetEscalationMatricesByAssignmentGroupIdAsync(groupId, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetFirstLevelEscalationMatrixAsync(groupId, cancellationToken).ConfigureAwait(true));
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.DeleteEscalationMatrixAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.DeactivateEscalationMatrixAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.GetEscalationMatricesByAssignmentGroupIdAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetAutomationRuleByIdAsync_ReturnsEveryColumn_AndDeactivationKeepsTheRow()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AutomationRuleCreateRequest request = new()
		{
			Description = $"Restart {Guid.NewGuid():N}",
			Order = 7,
			Tool = AutomationTool.Ansible,
			ToolConfig = new JsonObject { ["job_template_id"] = 42 },
			Metadata = new JsonObject { ["owner"] = "ops" },
		};
		Guid id = await dataOperations.CreateAutomationRuleAsync(request, cancellationToken).ConfigureAwait(true);

		AutomationRule stored = (await dataOperations.GetAutomationRuleByIdAsync(id, cancellationToken).ConfigureAwait(true))!;
		Assert.True(await dataOperations.DeactivateAutomationRuleAsync(id, cancellationToken).ConfigureAwait(true));
		AutomationRule deactivated = (await dataOperations.GetAutomationRuleByIdAsync(id, cancellationToken).ConfigureAwait(true))!;

		Assert.Equal(id, stored.Id);
		Assert.Equal(request.Description, stored.Description);
		Assert.Equal(7, stored.Order);
		Assert.Equal(AutomationTool.Ansible, stored.Tool);
		Assert.True(JsonNode.DeepEquals(request.Conditions, stored.Conditions));
		Assert.True(JsonNode.DeepEquals(request.ToolConfig, stored.ToolConfig));
		Assert.True(JsonNode.DeepEquals(request.Metadata, stored.Metadata));
		Assert.True(stored.IsActive);
		Assert.Equal(DateTimeKind.Utc, stored.CreatedAt.Kind);
		Assert.False(deactivated.IsActive);
		Assert.DoesNotContain(await dataOperations.GetActiveAutomationRulesAsync(cancellationToken).ConfigureAwait(true), rule => rule.Id == id);
		Assert.Null(await dataOperations.GetAutomationRuleByIdAsync(Guid.NewGuid(), cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeactivateAutomationRuleAsync(Guid.NewGuid(), cancellationToken).ConfigureAwait(true));
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.GetAutomationRuleByIdAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.DeactivateAutomationRuleAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
	}

	/// <summary>Creates an assignment group with a unique external identifier and name.</summary>
	private static Task<Guid> CreateAssignmentGroupAsync(IOpsRotaPlusDataOperations dataOperations, CancellationToken cancellationToken)
		=> dataOperations.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = $"er-{Guid.NewGuid():N}", GroupName = $"Escalation reads {Guid.NewGuid():N}" },
			cancellationToken);

	/// <summary>Creates a matrix row that reassigns to its own group.</summary>
	private static Task<Guid> CreateMatrixAsync(IOpsRotaPlusDataOperations dataOperations, Guid groupId, int level, CancellationToken cancellationToken)
		=> dataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = groupId, Level = level, Action = EscalationAction.Reassign, TargetGroupId = groupId },
			cancellationToken);

	/// <summary>Asserts that two matrix rows agree in every member; the conditions are compared as JSON.</summary>
	private static void AssertSameMatrix(EscalationMatrix expected, EscalationMatrix? actual)
	{
		Assert.NotNull(actual);
		Assert.True(JsonNode.DeepEquals(expected.Conditions, actual.Conditions));
		Assert.Equal(expected with { Conditions = actual.Conditions }, actual);
	}

	/// <summary>Builds an <see cref="IOpsRotaPlusDataOperations"/> through the real DI registration path, as the sibling cache tests do.</summary>
	private IOpsRotaPlusDataOperations CreateDataOperations()
	{
		ServiceCollection services = [];
		services.AddSingleton(fixture.DataSource);
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddOpsRotaPlusPostgreSQL();

		return services.BuildServiceProvider().GetRequiredService<IOpsRotaPlusDataOperations>();
	}
}
