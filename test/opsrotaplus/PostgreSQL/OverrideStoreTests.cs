// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves what an override changes and which ones are refused. The expectations come from the XML documentation of
/// <see cref="IOpsRotaPlusOverrideStore"/>: ranges include their start and not their end, an override of the whole group
/// wins over one of a person, one of a person replaces only that person, and overrides never overlap or chain.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OverrideStoreTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	// Whole seconds: timestamptz keeps microseconds, so a boundary compares exactly.
	private readonly DateTime _now = new(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);

	[Fact]
	public async Task GetOnCallAsync_WithoutAnOverride_GivesTheHighestPriorityOnShift()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid first = await OnShiftAsync(seed, groupId, 5, cancellationToken).ConfigureAwait(true);
		Guid second = await OnShiftAsync(seed, groupId, 5, cancellationToken).ConfigureAwait(true);
		_ = await OnShiftAsync(seed, groupId, 1, cancellationToken).ConfigureAwait(true);

		IReadOnlyList<Guid> onCall = await Overrides().GetOnCallAsync(groupId, _now, cancellationToken).ConfigureAwait(true);

		Assert.Equal(new[] { first, second }.Order(), onCall);
	}

	[Fact]
	public async Task GetOnCallAsync_WithAnOverrideOfAPerson_ReplacesOnlyThatPersonDuringTheRange()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid replaced = await OnShiftAsync(seed, groupId, 0, cancellationToken).ConfigureAwait(true);
		Guid other = await OnShiftAsync(seed, groupId, 0, cancellationToken).ConfigureAwait(true);
		// The new person has no shift.
		Guid replacing = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, replaced, replacing, 0, 1), cancellationToken).ConfigureAwait(true);

		IReadOnlyList<Guid> before = await overrides.GetOnCallAsync(groupId, _now.AddSeconds(-1), cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Guid> atStart = await overrides.GetOnCallAsync(groupId, _now, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Guid> atEnd = await overrides.GetOnCallAsync(groupId, _now.AddHours(1), cancellationToken).ConfigureAwait(true);

		Assert.Equal(new[] { replaced, other }.Order(), before);
		Assert.Equal(new[] { replacing, other }.Order(), atStart);
		Assert.Equal(new[] { replaced, other }.Order(), atEnd);
	}

	[Fact]
	public async Task GetOnCallAsync_WithOverridesOfTheGroupAndOfAPerson_GivesOnlyThePersonOfTheGroupOverride()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid replaced = await OnShiftAsync(seed, groupId, 0, cancellationToken).ConfigureAwait(true);
		_ = await OnShiftAsync(seed, groupId, 0, cancellationToken).ConfigureAwait(true);
		Guid forPerson = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid forGroup = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, replaced, forPerson, -1, 1), cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, null, forGroup, -1, 1), cancellationToken).ConfigureAwait(true);

		IReadOnlyList<Guid> onCall = await overrides.GetOnCallAsync(groupId, _now, cancellationToken).ConfigureAwait(true);

		Assert.Equal([forGroup], onCall);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GetOnCallAsync_WithAnInactiveNewPerson_IgnoresTheOverride(bool wholeGroup)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid replaced = await OnShiftAsync(seed, groupId, 0, cancellationToken).ConfigureAwait(true);
		Guid replacing = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, wholeGroup ? null : replaced, replacing, -1, 1), cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Guid> active = await overrides.GetOnCallAsync(groupId, _now, cancellationToken).ConfigureAwait(true);

		Assert.True(await seed.DataOperations.DeactivateUserAsync(replacing, cancellationToken).ConfigureAwait(true));
		IReadOnlyList<Guid> inactive = await overrides.GetOnCallAsync(groupId, _now, cancellationToken).ConfigureAwait(true);

		Assert.Equal([replacing], active);
		Assert.Equal([replaced], inactive);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CreateAsync_OverlappingAnotherOfTheSameTarget_IsRefused(bool wholeGroup)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid? replaced = wholeGroup ? null : await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid first = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid second = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, replaced, first, 0, 2), cancellationToken).ConfigureAwait(true);

		OnCallOverrideConflictException exception = await Assert.ThrowsAsync<OnCallOverrideConflictException>(
			() => overrides.CreateAsync(Request(groupId, replaced, second, 1, 3), cancellationToken)).ConfigureAwait(true);

		Assert.Equal(OnCallOverrideConflict.Overlap, exception.Conflict);
	}

	[Fact]
	public async Task CreateAsync_ForAdjacentRanges_HandsOverAtTheBoundary()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid first = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid second = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, null, first, 0, 1), cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, null, second, 1, 2), cancellationToken).ConfigureAwait(true);

		IReadOnlyList<Guid> before = await overrides.GetOnCallAsync(groupId, _now.AddHours(1).AddSeconds(-1), cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Guid> at = await overrides.GetOnCallAsync(groupId, _now.AddHours(1), cancellationToken).ConfigureAwait(true);

		Assert.Equal([first], before);
		Assert.Equal([second], at);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CreateAsync_MakingAChainInEitherOrder_IsRefused(bool reversed)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid a = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid b = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid c = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		OnCallOverrideCreateRequest aByB = Request(groupId, a, b, 0, 2);
		OnCallOverrideCreateRequest bByC = Request(groupId, b, c, 1, 3);
		_ = await overrides.CreateAsync(reversed ? bByC : aByB, cancellationToken).ConfigureAwait(true);

		OnCallOverrideConflictException exception = await Assert.ThrowsAsync<OnCallOverrideConflictException>(
			() => overrides.CreateAsync(reversed ? aByB : bByC, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(OnCallOverrideConflict.Chain, exception.Conflict);
	}

	[Fact]
	public async Task CreateAsync_WithAReplacedPersonTakingTheWholeGroup_IsRefused()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid a = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid b = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, a, b, 0, 2), cancellationToken).ConfigureAwait(true);

		OnCallOverrideConflictException exception = await Assert.ThrowsAsync<OnCallOverrideConflictException>(
			() => overrides.CreateAsync(Request(groupId, null, a, 1, 3), cancellationToken)).ConfigureAwait(true);

		Assert.Equal(OnCallOverrideConflict.Chain, exception.Conflict);
	}

	[Fact]
	public async Task CreateAsync_OfBothHalvesOfAChainAtOnce_AcceptsOnlyOne()
	{
		const int ROUNDS = 10;
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid a = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid b = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid c = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		for (int round = 0; round < ROUNDS; round++)
		{
			Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);

			bool[] accepted = await Task.WhenAll(
				new[] { Request(groupId, a, b, 0, 2), Request(groupId, b, c, 0, 2) }
					.Select(request => Task.Run(() => AcceptedAsync(overrides, request, cancellationToken), cancellationToken))).ConfigureAwait(true);

			Assert.Single(accepted, static one => one);
		}
	}

	[Fact]
	public async Task CancelAsync_KeepsTheRowWithWhoCancelledAndEndsItsEffect()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid replaced = await OnShiftAsync(seed, groupId, 0, cancellationToken).ConfigureAwait(true);
		Guid replacing = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid id;
		using (OpsRotaPlusAuditActor.Begin("adder"))
		{
			id = await overrides.CreateAsync(Request(groupId, replaced, replacing, -1, 1), cancellationToken).ConfigureAwait(true);
		}

		bool cancelled;
		using (OpsRotaPlusAuditActor.Begin("canceller"))
		{
			cancelled = await overrides.CancelAsync(id, cancellationToken).ConfigureAwait(true);
		}

		bool again = await overrides.CancelAsync(id, cancellationToken).ConfigureAwait(true);
		OnCallOverride? kept = await overrides.GetAsync(id, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Guid> onCall = await overrides.GetOnCallAsync(groupId, _now, cancellationToken).ConfigureAwait(true);

		Assert.True(cancelled);
		Assert.False(again);
		Assert.NotNull(kept);
		Assert.NotNull(kept.CancelledAt);
		Assert.Equal("canceller", kept.CancelledBy);
		Assert.Equal("adder", kept.CreatedBy);
		Assert.Equal([replaced], onCall);
		// A cancelled override is no conflict.
		Assert.NotEqual(Guid.Empty, await overrides.CreateAsync(Request(groupId, replaced, replacing, -1, 1), cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task ListAsync_GivesTheOverridesThatOverlapTheRange()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid user = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, null, user, -2, 0), cancellationToken).ConfigureAwait(true);
		Guid inside = await overrides.CreateAsync(
			Request(groupId, null, user, 0, 1) with { Reason = "leave" }, cancellationToken).ConfigureAwait(true);
		Guid dropped = await overrides.CreateAsync(Request(groupId, null, user, 1, 2), cancellationToken).ConfigureAwait(true);
		_ = await overrides.CreateAsync(Request(groupId, null, user, 2, 3), cancellationToken).ConfigureAwait(true);
		Assert.True(await overrides.CancelAsync(dropped, cancellationToken).ConfigureAwait(true));

		IReadOnlyList<OnCallOverride> live = await overrides.ListAsync(_now, _now.AddHours(2), groupId, cancellationToken: cancellationToken).ConfigureAwait(true);
		IReadOnlyList<OnCallOverride> all = await overrides.ListAsync(_now, _now.AddHours(2), groupId, true, cancellationToken).ConfigureAwait(true);

		OnCallOverride only = Assert.Single(live);
		Assert.Equal(inside, only.Id);
		Assert.Equal("leave", only.Reason);
		Assert.Null(only.ReplacedUserId);
		Assert.Equal(user, only.UserId);
		Assert.Equal(_now, only.StartTime);
		Assert.Equal(_now.AddHours(1), only.EndTime);
		Assert.Equal([inside, dropped], all.Select(static item => item.Id));
	}

	[Fact]
	public async Task MarkNotifiedAsync_KeepsTheFirstTime()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid user = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		Guid id = await overrides.CreateAsync(Request(groupId, null, user, 0, 1), cancellationToken).ConfigureAwait(true);

		bool first = await overrides.MarkNotifiedAsync(id, cancellationToken).ConfigureAwait(true);
		DateTime? notified = (await overrides.GetAsync(id, cancellationToken).ConfigureAwait(true))?.NotifiedAt;
		bool second = await overrides.MarkNotifiedAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.True(first);
		Assert.False(second);
		Assert.NotNull(notified);
		Assert.Equal(notified, (await overrides.GetAsync(id, cancellationToken).ConfigureAwait(true))?.NotifiedAt);
	}

	[Fact]
	public async Task CreateAsync_WithTheReplacedPersonOrAnEmptyRange_IsRefused()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusOverrideStore overrides = Overrides();
		Guid user = Guid.NewGuid();

		_ = await Assert.ThrowsAsync<ArgumentException>(
			() => overrides.CreateAsync(Request(Guid.NewGuid(), user, user, 0, 1), cancellationToken)).ConfigureAwait(true);
		_ = await Assert.ThrowsAsync<ArgumentException>(
			() => overrides.CreateAsync(Request(Guid.NewGuid(), null, user, 1, 1), cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task AssignOnCallAsync_AfterTheAssigneeIsReplaced_GivesTheAlertToTheNewPerson()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AlertSeed seed = new(fixture);
		Guid groupId = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
		Guid replaced = await OnShiftAsync(seed, groupId, 0, cancellationToken).ConfigureAwait(true);
		Guid replacing = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		AlertOpenResult opened = await seed.Store.CreateOrGetAsync(
			new AlertOpenRequest { AssignmentGroupId = groupId, DedupKey = $"override-{Guid.NewGuid():N}" },
			AlertSeverity.High,
			cancellationToken).ConfigureAwait(true);
		Guid? first = await seed.Store.AssignOnCallAsync(opened.Alert.Id, groupId, 1, cancellationToken).ConfigureAwait(true);
		_ = await Overrides().CreateAsync(Request(groupId, replaced, replacing, -1, 1), cancellationToken).ConfigureAwait(true);

		Guid? second = await seed.Store.AssignOnCallAsync(opened.Alert.Id, groupId, 1, cancellationToken).ConfigureAwait(true);

		Assert.Equal(replaced, first);
		Assert.Equal(replacing, second);
	}

	private OpsRotaPlusOverrideStore Overrides() => new(fixture.DataSource);

	private OnCallOverrideCreateRequest Request(Guid groupId, Guid? replaced, Guid user, int fromHours, int toHours)
		=> new()
		{
			AssignmentGroupId = groupId,
			ReplacedUserId = replaced,
			UserId = user,
			StartTime = _now.AddHours(fromHours),
			EndTime = _now.AddHours(toHours),
		};

	private static async Task<bool> AcceptedAsync(OpsRotaPlusOverrideStore overrides, OnCallOverrideCreateRequest request, CancellationToken cancellationToken)
	{
		try
		{
			return await overrides.CreateAsync(request, cancellationToken).ConfigureAwait(false) != Guid.Empty;
		}
		catch (OnCallOverrideConflictException exception) when (exception.Conflict == OnCallOverrideConflict.Chain)
		{
			return false;
		}
	}

	private async Task<Guid> OnShiftAsync(AlertSeed seed, Guid groupId, int priority, CancellationToken cancellationToken)
	{
		Guid userId = await seed.UserAsync(cancellationToken).ConfigureAwait(true);
		_ = await seed.DataOperations.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest
			{
				AssignmentGroupId = groupId,
				UserId = userId,
				Priority = priority,
				StartTime = _now.AddHours(-3),
				EndTime = _now.AddHours(3)
			},
			cancellationToken).ConfigureAwait(true);

		return userId;
	}
}
