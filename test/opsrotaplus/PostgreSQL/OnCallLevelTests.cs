// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves what the <c>escalation_matrix</c> constraints accept for a level that pages the person on call: a level names
/// exactly one of a user, a group or on-call, and a reassign level is never on-call.
/// </summary>
/// <remarks>Raw SQL against the shared PostgreSQL container, because these are properties of the schema.</remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OnCallLevelTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	public async Task NotifyLevel_WithOnCallAsItsOnlyTarget_IsAccepted()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);

		await InsertLevelAsync(groupId, "notify", userId: null, targetGroupId: null, onCall: true, cancellationToken).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(true, true, false)]
	[InlineData(true, false, true)]
	[InlineData(false, true, true)]
	public async Task NotifyLevel_WithNoneOrTwoTargets_IsRejected(bool hasUser, bool hasGroup, bool onCall)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid? userId = hasUser ? await seed.UserAsync(cancellationToken).ConfigureAwait(true) : null;
		Guid? targetGroupId = hasGroup
			? await seed.DataOperations.CreateGroupAsync(new GroupCreateRequest { Name = $"on-call-{Guid.NewGuid():N}" }, cancellationToken).ConfigureAwait(true)
			: null;

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => InsertLevelAsync(groupId, "notify", userId, targetGroupId, onCall, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
		Assert.Equal("chk_escalation_target", exception.ConstraintName);
	}

	[Fact]
	public async Task ReassignLevel_WithOnCall_IsRejected()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => InsertLevelAsync(groupId, "reassign", userId: null, targetGroupId: null, onCall: true, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
		Assert.Equal("chk_escalation_action", exception.ConstraintName);
	}

	[Fact]
	public async Task CreatedOnCallLevel_IsReadAsOnCallByEveryQuery()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		IOpsRotaPlusDataOperations operations = seed.DataOperations;
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid userId = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid first = await operations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = groupId, Level = 1, TargetOnCall = true, NotificationType = NotificationType.Email },
			cancellationToken).ConfigureAwait(true);
		Guid second = await operations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = groupId, Level = 2, TargetUserId = userId, NotificationType = NotificationType.Email },
			cancellationToken).ConfigureAwait(true);

		EscalationMatrix? byId = await operations.GetEscalationMatrixByIdAsync(first, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<EscalationMatrix> byGroup = await operations.GetEscalationMatricesByAssignmentGroupIdAsync(groupId, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<EscalationMatrix> active = await operations.GetActiveEscalationMatricesAsync(cancellationToken).ConfigureAwait(true);
		EscalationMatrix? firstLevel = await operations.GetFirstLevelEscalationMatrixAsync(groupId, cancellationToken).ConfigureAwait(true);
		EscalationMatrix? nextLevel = await operations.GetNextEscalationMatrixAsync(groupId, 0, cancellationToken).ConfigureAwait(true);
		EscalationMatrix? userLevel = await operations.GetEscalationMatrixByIdAsync(second, cancellationToken).ConfigureAwait(true);

		Assert.True(byId?.TargetOnCall);
		Assert.Null(byId?.TargetUserId);
		Assert.Null(byId?.TargetGroupId);
		Assert.Equal([true, false], byGroup.Select(static level => level.TargetOnCall));
		Assert.True(Assert.Single(active, level => level.Id == first).TargetOnCall);
		Assert.True(firstLevel?.TargetOnCall);
		Assert.True(nextLevel?.TargetOnCall);
		Assert.False(userLevel?.TargetOnCall);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task OnCallWithATargetId_IsAnArgumentException(bool userTarget)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid? userId = userTarget ? Guid.NewGuid() : null;
		Guid? groupId = userTarget ? null : Guid.NewGuid();

		await Assert.ThrowsAsync<ArgumentException>(() => seed.DataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = Guid.NewGuid(), TargetUserId = userId, TargetGroupId = groupId, TargetOnCall = true, NotificationType = NotificationType.Email },
			cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => seed.DataOperations.UpdateEscalationMatrixAsync(
			new EscalationMatrixUpdateRequest { Id = Guid.NewGuid(), TargetUserId = userId, TargetGroupId = groupId, TargetOnCall = true },
			cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Update_SetsKeepsAndClearsTheOnCallFlag()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		IOpsRotaPlusDataOperations operations = seed.DataOperations;
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid userId = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid coreGroupId = await operations.CreateGroupAsync(new GroupCreateRequest { Name = $"on-call-{Guid.NewGuid():N}" }, cancellationToken).ConfigureAwait(true);
		Guid id = await operations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = groupId, TargetUserId = userId, NotificationType = NotificationType.Email },
			cancellationToken).ConfigureAwait(true);

		async Task<EscalationMatrix> UpdatedAsync(EscalationMatrixUpdateRequest request)
		{
			Assert.True(await operations.UpdateEscalationMatrixAsync(request, cancellationToken).ConfigureAwait(true));
			EscalationMatrix? stored = await operations.GetEscalationMatrixByIdAsync(id, cancellationToken).ConfigureAwait(true);
			Assert.NotNull(stored);

			return stored;
		}

		EscalationMatrix onCall = await UpdatedAsync(new() { Id = id, TargetOnCall = true, ClearTargetUserId = true }).ConfigureAwait(true);
		EscalationMatrix kept = await UpdatedAsync(new() { Id = id, DelaySeconds = 90 }).ConfigureAwait(true);
		EscalationMatrix user = await UpdatedAsync(new() { Id = id, TargetUserId = userId }).ConfigureAwait(true);
		_ = await UpdatedAsync(new() { Id = id, TargetOnCall = true, ClearTargetUserId = true }).ConfigureAwait(true);
		EscalationMatrix group = await UpdatedAsync(new() { Id = id, TargetGroupId = coreGroupId }).ConfigureAwait(true);

		Assert.True(onCall.TargetOnCall);
		Assert.Null(onCall.TargetUserId);
		Assert.True(kept.TargetOnCall);
		Assert.False(user.TargetOnCall);
		Assert.Equal(userId, user.TargetUserId);
		Assert.False(group.TargetOnCall);
		Assert.Equal(coreGroupId, group.TargetGroupId);
	}

	private async Task InsertLevelAsync(Guid assignmentGroupId, string action, Guid? userId, Guid? targetGroupId, bool onCall, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"""
			INSERT INTO opsrotaplus.escalation_matrix (assignment_group_id, action, target_user_id, target_group_id, target_on_call, notification_type)
			VALUES ($1, $2, $3, $4, $5, $6)
			""");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.Add(new NpgsqlParameter { Value = assignmentGroupId });
			command.Parameters.Add(new NpgsqlParameter { Value = action });
			command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = userId.HasValue ? userId.Value : DBNull.Value });
			command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Uuid, Value = targetGroupId.HasValue ? targetGroupId.Value : DBNull.Value });
			command.Parameters.Add(new NpgsqlParameter { Value = onCall });
			command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Text, Value = action == "notify" ? "email" : DBNull.Value });
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
