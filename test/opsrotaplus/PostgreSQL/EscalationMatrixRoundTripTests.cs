// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves <see cref="IOpsRotaPlusDataOperations.CreateEscalationMatrixAsync"/>,
/// <see cref="IOpsRotaPlusDataOperations.GetEscalationMatrixByIdAsync"/> and
/// <see cref="IOpsRotaPlusDataOperations.UpdateEscalationMatrixAsync"/> round-trip an <see cref="EscalationAction"/>
/// and a <see cref="NotificationType"/> through the text columns <c>action</c> and <c>notification_type</c>, whose
/// labels are lowercase.
/// </summary>
/// <remarks>
/// <para>
/// Against a real PostgreSQL container: the defect this guards (a CLR member spelling stored where a check constraint
/// allows only the lowercase labels) is a database rejection that a fake could not reproduce.
/// </para>
/// <para>
/// A <c>notify</c> row's <c>TARGET_GROUP_ID</c> must name a <c>CORE.GROUPS</c> row and a <c>reassign</c> row's an
/// <c>OPSROTAPLUS.ASSIGNMENT_GROUPS</c> row (<c>CHECK_ESCALATION_TARGET_GROUP_FK</c>), so an update that switches the
/// action also switches the target group. Every test builds its own groups and matrix, so tests never interfere with
/// each other.
/// </para>
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EscalationMatrixRoundTripTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateAndGet_RoundTripTheActionAndTheNotificationType()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid coreGroupId = await CreateCoreGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid assignmentGroupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);

		Guid notifyId = await dataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = assignmentGroupId, Action = EscalationAction.Notify, TargetGroupId = coreGroupId, NotificationType = NotificationType.PhoneCall },
			cancellationToken).ConfigureAwait(true);
		Guid reassignId = await dataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = assignmentGroupId, Level = 2, Action = EscalationAction.Reassign, TargetGroupId = assignmentGroupId },
			cancellationToken).ConfigureAwait(true);

		EscalationMatrix? notify = await dataOperations.GetEscalationMatrixByIdAsync(notifyId, cancellationToken).ConfigureAwait(true);
		EscalationMatrix? reassign = await dataOperations.GetEscalationMatrixByIdAsync(reassignId, cancellationToken).ConfigureAwait(true);

		Assert.Equal(EscalationAction.Notify, notify?.Action);
		Assert.Equal(NotificationType.PhoneCall, notify?.NotificationType);
		Assert.Equal(EscalationAction.Reassign, reassign?.Action);
		Assert.Null(reassign?.NotificationType);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateGetUpdateGet_RoundTripAnEscalationMatrix()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid coreGroupId = await CreateCoreGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid assignmentGroupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);

		Guid matrixId = await dataOperations.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest { AssignmentGroupId = assignmentGroupId, Action = EscalationAction.Notify, TargetGroupId = coreGroupId, NotificationType = NotificationType.Email },
			cancellationToken).ConfigureAwait(true);
		EscalationMatrix? created = await dataOperations.GetEscalationMatrixByIdAsync(matrixId, cancellationToken).ConfigureAwait(true);

		bool updated = await dataOperations.UpdateEscalationMatrixAsync(
			new EscalationMatrixUpdateRequest { Id = matrixId, Action = EscalationAction.Reassign, TargetGroupId = assignmentGroupId, NotificationType = NotificationType.MicrosoftTeams },
			cancellationToken).ConfigureAwait(true);
		EscalationMatrix? changed = await dataOperations.GetEscalationMatrixByIdAsync(matrixId, cancellationToken).ConfigureAwait(true);

		Assert.Equal(EscalationAction.Notify, created?.Action);
		Assert.Equal(NotificationType.Email, created?.NotificationType);
		Assert.True(updated);
		Assert.Equal(EscalationAction.Reassign, changed?.Action);
		Assert.Equal(assignmentGroupId, changed?.TargetGroupId);
		Assert.Equal(NotificationType.MicrosoftTeams, changed?.NotificationType);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateEscalationMatrixAsync_WithAnAction_StoresIt()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid coreGroupId = await CreateCoreGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid assignmentGroupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid matrixId = await SeedMatrixAsync(assignmentGroupId, "notify", coreGroupId, "email", cancellationToken).ConfigureAwait(true);

		bool toReassign = await dataOperations.UpdateEscalationMatrixAsync(
			new EscalationMatrixUpdateRequest { Id = matrixId, Action = EscalationAction.Reassign, TargetGroupId = assignmentGroupId },
			cancellationToken).ConfigureAwait(true);
		EscalationMatrix? afterReassign = await dataOperations.GetEscalationMatrixByIdAsync(matrixId, cancellationToken).ConfigureAwait(true);

		bool toNotify = await dataOperations.UpdateEscalationMatrixAsync(
			new EscalationMatrixUpdateRequest { Id = matrixId, Action = EscalationAction.Notify, TargetGroupId = coreGroupId },
			cancellationToken).ConfigureAwait(true);
		EscalationMatrix? afterNotify = await dataOperations.GetEscalationMatrixByIdAsync(matrixId, cancellationToken).ConfigureAwait(true);

		Assert.True(toReassign);
		Assert.Equal(EscalationAction.Reassign, afterReassign?.Action);
		Assert.True(toNotify);
		Assert.Equal(EscalationAction.Notify, afterNotify?.Action);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateEscalationMatrixAsync_WithoutAnAction_KeepsTheStoredAction()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid assignmentGroupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid matrixId = await SeedMatrixAsync(assignmentGroupId, "reassign", assignmentGroupId, null, cancellationToken).ConfigureAwait(true);

		bool updated = await dataOperations.UpdateEscalationMatrixAsync(
			new EscalationMatrixUpdateRequest { Id = matrixId, DelaySeconds = 90 },
			cancellationToken).ConfigureAwait(true);
		EscalationMatrix? stored = await dataOperations.GetEscalationMatrixByIdAsync(matrixId, cancellationToken).ConfigureAwait(true);

		Assert.True(updated);
		Assert.Equal(EscalationAction.Reassign, stored?.Action);
		Assert.Equal(90, stored?.DelaySeconds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateEscalationMatrixAsync_DeactivatingARowWhoseTargetGroupWasDeleted_Succeeds()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid coreGroupId = await CreateCoreGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid assignmentGroupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid matrixId = await SeedMatrixAsync(assignmentGroupId, "notify", coreGroupId, "email", cancellationToken).ConfigureAwait(true);
		Assert.True(await dataOperations.DeleteGroupAsync(coreGroupId, cancellationToken).ConfigureAwait(true));

		bool updated = await dataOperations.UpdateEscalationMatrixAsync(
			new EscalationMatrixUpdateRequest { Id = matrixId, IsActive = false },
			cancellationToken).ConfigureAwait(true);
		EscalationMatrix? stored = await dataOperations.GetEscalationMatrixByIdAsync(matrixId, cancellationToken).ConfigureAwait(true);

		Assert.True(updated);
		Assert.False(stored?.IsActive);
	}

	/// <summary>
	/// Inserts a matrix row with plain SQL, so the update tests exercise the update path on its own, independent of
	/// <see cref="IOpsRotaPlusDataOperations.CreateEscalationMatrixAsync"/>.
	/// </summary>
	private async Task<Guid> SeedMatrixAsync(Guid assignmentGroupId, string action, Guid targetGroupId, string? notificationType, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"""
			INSERT INTO OPSROTAPLUS.ESCALATION_MATRIX (ASSIGNMENT_GROUP_ID, ACTION, TARGET_GROUP_ID, NOTIFICATION_TYPE)
			VALUES (@ASSIGNMENT_GROUP_ID, @ACTION, @TARGET_GROUP_ID, @NOTIFICATION_TYPE)
			RETURNING ID
			""");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("@ASSIGNMENT_GROUP_ID", assignmentGroupId);
			command.Parameters.AddWithValue("@ACTION", action);
			command.Parameters.AddWithValue("@TARGET_GROUP_ID", targetGroupId);
			command.Parameters.AddWithValue("@NOTIFICATION_TYPE", (object?)notificationType ?? DBNull.Value);

			return (Guid)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	/// <summary>Inserts a <c>CORE.GROUPS</c> row, the target a <c>notify</c> row's group must name, and returns its primary key.</summary>
	private async Task<Guid> CreateCoreGroupAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("INSERT INTO CORE.GROUPS (NAME) VALUES (@NAME) RETURNING ID");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("@NAME", $"esc-core-{Guid.NewGuid():N}");

			return (Guid)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	/// <summary>Creates an assignment group with a unique external identifier and name, and returns its primary key.</summary>
	private static Task<Guid> CreateAssignmentGroupAsync(IOpsRotaPlusDataOperations dataOperations, CancellationToken cancellationToken)
		=> dataOperations.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = $"esc-{Guid.NewGuid():N}", GroupName = $"Escalation round trip {Guid.NewGuid():N}" },
			cancellationToken);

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
