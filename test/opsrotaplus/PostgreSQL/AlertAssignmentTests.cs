// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves how <see cref="IOpsRotaPlusAlertStore.AssignOnCallAsync"/> and <see cref="IOpsRotaPlusAlertStore.GetNextOnCallAsync"/>
/// take the people on shift in turn. The expectations come from the XML documentation of those members; a higher
/// <c>shift_roster.priority</c> is preferred, as the column comment of the baseline script says.
/// </summary>
/// <remarks>Against a real PostgreSQL container, because the turn rests on row locks.</remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertAssignmentTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	public async Task AssignOnCallAsync_ConcurrentlyForOneGroup_GivesDifferentPeople()
	{
		const int PEOPLE = 4;
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		List<Guid> users = [];
		List<Guid> alerts = [];
		for (int i = 0; i < PEOPLE; i++)
		{
			users.Add((await OnShiftAsync(seed, groupId, priority: 0, cancellationToken).ConfigureAwait(true)).UserId);
			alerts.Add(await AlertAsync(seed, groupId, cancellationToken).ConfigureAwait(true));
		}

		Guid?[] assigned = await Task.WhenAll(alerts
			.Select(alertId => Task.Run(() => seed.Store.AssignOnCallAsync(alertId, groupId, 1, cancellationToken), cancellationToken))).ConfigureAwait(true);

		Assert.Equal(users.Order(), assigned.Select(static userId => userId.GetValueOrDefault()).Order());
	}

	[Fact]
	public async Task AssignOnCallAsync_Retried_KeepsThePerson()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		_ = await OnShiftAsync(seed, groupId, priority: 0, cancellationToken).ConfigureAwait(true);
		_ = await OnShiftAsync(seed, groupId, priority: 0, cancellationToken).ConfigureAwait(true);
		Guid alertId = await AlertAsync(seed, groupId, cancellationToken).ConfigureAwait(true);

		Guid? first = await seed.Store.AssignOnCallAsync(alertId, groupId, 1, cancellationToken).ConfigureAwait(true);
		Guid? retried = await seed.Store.AssignOnCallAsync(alertId, groupId, 1, cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alertId, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(first);
		Assert.Equal(first, retried);
		Assert.Equal(first, stored?.AssigneeUserId);
	}

	[Fact]
	public async Task AssignOnCallAsync_AfterTheShiftEnds_TakesThePersonNowOnShift()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Shift early = await OnShiftAsync(seed, groupId, priority: 0, cancellationToken).ConfigureAwait(true);
		Guid alertId = await AlertAsync(seed, groupId, cancellationToken).ConfigureAwait(true);
		Guid? first = await seed.Store.AssignOnCallAsync(alertId, groupId, 1, cancellationToken).ConfigureAwait(true);

		Shift late = await OnShiftAsync(seed, groupId, priority: 0, cancellationToken).ConfigureAwait(true);
		await EndShiftAsync(seed, early, cancellationToken).ConfigureAwait(true);
		Guid? handedOver = await seed.Store.AssignOnCallAsync(alertId, groupId, 1, cancellationToken).ConfigureAwait(true);
		await EndShiftAsync(seed, late, cancellationToken).ConfigureAwait(true);
		Guid? nobody = await seed.Store.AssignOnCallAsync(alertId, groupId, 1, cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alertId, cancellationToken).ConfigureAwait(true);

		Assert.Equal(early.UserId, first);
		Assert.Equal(late.UserId, handedOver);
		Assert.Null(nobody);
		Assert.Equal(late.UserId, stored?.AssigneeUserId);
	}

	[Fact]
	public async Task AssignOnCallAsync_WithOnlyADeactivatedUserOnShift_AnswersNobody()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Shift shift = await OnShiftAsync(seed, groupId, priority: 0, cancellationToken).ConfigureAwait(true);
		Assert.True(await seed.DataOperations.DeactivateUserAsync(shift.UserId, cancellationToken).ConfigureAwait(true));
		Guid alertId = await AlertAsync(seed, groupId, cancellationToken).ConfigureAwait(true);

		Guid? assigned = await seed.Store.AssignOnCallAsync(alertId, groupId, 1, cancellationToken).ConfigureAwait(true);

		Assert.Null(assigned);
	}

	[Fact]
	public async Task AssignOnCallAsync_ForAResolvedOrUnknownAlert_AnswersNobody()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		_ = await OnShiftAsync(seed, groupId, priority: 0, cancellationToken).ConfigureAwait(true);
		Guid alertId = await AlertAsync(seed, groupId, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.ResolveAsync(alertId, new AlertActor { Name = "first" }, cancellationToken).ConfigureAwait(true);

		Guid? resolved = await seed.Store.AssignOnCallAsync(alertId, groupId, 1, cancellationToken).ConfigureAwait(true);
		Guid? unknown = await seed.Store.AssignOnCallAsync(Guid.NewGuid(), groupId, 1, cancellationToken).ConfigureAwait(true);

		Assert.Null(resolved);
		Assert.Null(unknown);
	}

	[Fact]
	public async Task GetNextOnCallAsync_TakesTheHighestPriorityTierInTurn()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid first = (await OnShiftAsync(seed, groupId, priority: 5, cancellationToken).ConfigureAwait(true)).UserId;
		Guid second = (await OnShiftAsync(seed, groupId, priority: 5, cancellationToken).ConfigureAwait(true)).UserId;
		_ = await OnShiftAsync(seed, groupId, priority: 1, cancellationToken).ConfigureAwait(true);
		DateTime now = DateTime.UtcNow;

		Guid? turnOne = await seed.Store.GetNextOnCallAsync(groupId, now, cancellationToken: cancellationToken).ConfigureAwait(true);
		Guid? turnTwo = await seed.Store.GetNextOnCallAsync(groupId, now, cancellationToken: cancellationToken).ConfigureAwait(true);
		Guid? turnThree = await seed.Store.GetNextOnCallAsync(groupId, now, cancellationToken: cancellationToken).ConfigureAwait(true);
		Guid? withoutFirst = await seed.Store.GetNextOnCallAsync(groupId, now, [first], cancellationToken).ConfigureAwait(true);
		Guid? nextWeek = await seed.Store.GetNextOnCallAsync(groupId, now.AddDays(7), cancellationToken: cancellationToken).ConfigureAwait(true);

		Assert.Equal(new[] { first, second }.Order(), new[] { turnOne.GetValueOrDefault(), turnTwo.GetValueOrDefault() }.Order());
		Assert.Equal(turnOne, turnThree);
		Assert.Equal(second, withoutFirst);
		Assert.Null(nextWeek);
	}

	[Fact]
	public async Task AssignOnCallAsync_ForASupersededRun_LeavesTheAssigneeOfTheNewRunAlone()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid targetGroupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		_ = await OnShiftAsync(seed, groupId, priority: 0, cancellationToken).ConfigureAwait(true);
		Guid onCallInTarget = (await OnShiftAsync(seed, targetGroupId, priority: 0, cancellationToken).ConfigureAwait(true)).UserId;
		Guid alertId = await AlertAsync(seed, groupId, cancellationToken).ConfigureAwait(true);
		Assert.Equal(2, await seed.Store.ReassignAsync(alertId, targetGroupId, 1, cancellationToken).ConfigureAwait(true));

		Guid? superseded = await seed.Store.AssignOnCallAsync(alertId, groupId, 1, cancellationToken).ConfigureAwait(true);
		Alert? stored = await seed.Store.GetAsync(alertId, cancellationToken).ConfigureAwait(true);
		Guid? current = await seed.Store.AssignOnCallAsync(alertId, targetGroupId, 2, cancellationToken).ConfigureAwait(true);

		Assert.Null(superseded);
		Assert.Null(stored?.AssigneeUserId);
		Assert.Equal(onCallInTarget, current);
	}

	private static async Task<Shift> OnShiftAsync(AlertSeed seed, Guid groupId, int priority, CancellationToken cancellationToken)
	{
		Guid userId = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid rosterId = await seed.DataOperations.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest
			{
				AssignmentGroupId = groupId,
				UserId = userId,
				Priority = priority,
				StartTime = DateTime.UtcNow.AddHours(-2),
				EndTime = DateTime.UtcNow.AddHours(2)
			},
			cancellationToken).ConfigureAwait(true);

		return new Shift(rosterId, userId);
	}

	private static async Task EndShiftAsync(AlertSeed seed, Shift shift, CancellationToken cancellationToken)
		=> Assert.True(await seed.DataOperations.UpdateShiftRosterAsync(
			new ShiftRosterUpdateRequest { Id = shift.RosterId, EndTime = DateTime.UtcNow.AddHours(-1) },
			cancellationToken).ConfigureAwait(true));

	private static async Task<Guid> AlertAsync(AlertSeed seed, Guid groupId, CancellationToken cancellationToken)
	{
		AlertOpenResult result = await seed.Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = $"assign-{Guid.NewGuid():N}" },
			AlertSeverity.High,
			cancellationToken).ConfigureAwait(true);

		return result.Alert.Id;
	}

	private sealed record Shift(Guid RosterId, Guid UserId);
}
