// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Characterizes the shift roster reads and writes of <see cref="IOpsRotaPlusDataOperations"/>.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container. The tests state what the store does today, including the behaviour that looks odd, so that a change of
/// the data access code cannot alter it unnoticed. Every test creates its own rows with unique names and looks only at those.
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShiftRosterRoundTripTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateShiftRosterAsync_RoundTripsEveryColumn_ThroughEveryRead()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid userId = Guid.NewGuid();
		DateTime now = WholeSecondsNow();
		ShiftRosterCreateRequest request = new()
		{
			AssignmentGroupId = groupId,
			UserId = userId,
			Priority = 5,
			StartTime = now.AddHours(-4),
			EndTime = now.AddHours(4),
			IsVirtual = true,
			Metadata = new JsonObject { ["desk"] = "remote" },
		};

		Guid id = await dataOperations.CreateShiftRosterAsync(request, cancellationToken).ConfigureAwait(true);
		ShiftRoster? byId = await dataOperations.GetShiftRosterByIdAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(byId);
		Assert.Equal(id, byId.Id);
		Assert.Equal(groupId, byId.AssignmentGroupId);
		Assert.Equal(userId, byId.UserId);
		Assert.Equal(5, byId.Priority);
		Assert.Equal(request.StartTime, byId.StartTime);
		Assert.Equal(request.EndTime, byId.EndTime);
		Assert.Equal(DateTimeKind.Utc, byId.StartTime.Kind);
		Assert.Equal(DateTimeKind.Utc, byId.EndTime.Kind);
		Assert.True(byId.IsVirtual);
		Assert.True(JsonNode.DeepEquals(request.Metadata, byId.Metadata));
		Assert.Equal(byId.CreatedAt, byId.UpdatedAt);

		DateTime from = now.AddDays(-1);
		DateTime to = now.AddDays(1);
		AssertSameShift(byId, Assert.Single(await dataOperations.GetShiftRostersByAssignmentGroupAsync(groupId, from, to, cancellationToken).ConfigureAwait(true)));
		AssertSameShift(byId, Assert.Single(await dataOperations.GetShiftRostersByUserAsync(userId, from, to, cancellationToken).ConfigureAwait(true)));
		AssertSameShift(byId, Assert.Single(await dataOperations.GetCurrentShiftsForGroupAsync(groupId, cancellationToken).ConfigureAwait(true)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CurrentAndFutureShifts_SplitAtTheCurrentTime_InStartOrderThenByPriority()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		DateTime now = WholeSecondsNow();
		Guid past = await CreateShiftAsync(dataOperations, groupId, now.AddHours(-20), now.AddHours(-12), priority: 0, cancellationToken).ConfigureAwait(true);
		Guid currentLow = await CreateShiftAsync(dataOperations, groupId, now.AddHours(-4), now.AddHours(4), priority: 1, cancellationToken).ConfigureAwait(true);
		Guid currentHigh = await CreateShiftAsync(dataOperations, groupId, now.AddHours(-4), now.AddHours(4), priority: 9, cancellationToken).ConfigureAwait(true);
		Guid later = await CreateShiftAsync(dataOperations, groupId, now.AddHours(30), now.AddHours(38), priority: 0, cancellationToken).ConfigureAwait(true);
		Guid soon = await CreateShiftAsync(dataOperations, groupId, now.AddHours(6), now.AddHours(14), priority: 0, cancellationToken).ConfigureAwait(true);

		IReadOnlyList<ShiftRoster> current = await dataOperations.GetCurrentShiftsForGroupAsync(groupId, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<ShiftRoster> future = await dataOperations.GetFutureShiftsForGroupAsync(groupId, now.AddDays(3), cancellationToken).ConfigureAwait(true);
		IReadOnlyList<ShiftRoster> nearFuture = await dataOperations.GetFutureShiftsForGroupAsync(groupId, now.AddHours(20), cancellationToken).ConfigureAwait(true);
		IReadOnlyList<ShiftRoster> all = await dataOperations.GetShiftRostersByAssignmentGroupAsync(groupId, now.AddDays(-3), now.AddDays(3), cancellationToken).ConfigureAwait(true);

		Assert.Equal([currentHigh, currentLow], current.Select(shift => shift.Id));
		Assert.Equal([soon, later], future.Select(shift => shift.Id));
		Assert.Equal([soon], nearFuture.Select(shift => shift.Id));
		Assert.Equal([past, currentHigh, currentLow, soon, later], all.Select(shift => shift.Id));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateShiftRosterAsync_ChangesTheGivenFields_AndKeepsTheOthers()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid otherGroupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		DateTime now = WholeSecondsNow();
		Guid id = await CreateShiftAsync(dataOperations, groupId, now.AddHours(1), now.AddHours(2), priority: 1, cancellationToken).ConfigureAwait(true);
		ShiftRoster before = (await dataOperations.GetShiftRosterByIdAsync(id, cancellationToken).ConfigureAwait(true))!;

		Assert.True(await dataOperations.UpdateShiftRosterAsync(new ShiftRosterUpdateRequest { Id = id, Priority = 7 }, cancellationToken).ConfigureAwait(true));
		ShiftRoster reprioritized = (await dataOperations.GetShiftRosterByIdAsync(id, cancellationToken).ConfigureAwait(true))!;
		Guid userId = Guid.NewGuid();
		Assert.True(await dataOperations.UpdateShiftRosterAsync(
			new ShiftRosterUpdateRequest
			{
				Id = id,
				AssignmentGroupId = otherGroupId,
				UserId = userId,
				StartTime = now.AddHours(3),
				EndTime = now.AddHours(5),
				IsVirtual = true,
				Metadata = new JsonObject { ["v"] = 2 },
			},
			cancellationToken).ConfigureAwait(true));
		ShiftRoster moved = (await dataOperations.GetShiftRosterByIdAsync(id, cancellationToken).ConfigureAwait(true))!;

		Assert.True(reprioritized.UpdatedAt >= before.UpdatedAt);
		AssertSameShift(before with { Priority = 7, UpdatedAt = reprioritized.UpdatedAt }, reprioritized);
		AssertSameShift(
			reprioritized with
			{
				AssignmentGroupId = otherGroupId,
				UserId = userId,
				StartTime = now.AddHours(3),
				EndTime = now.AddHours(5),
				IsVirtual = true,
				Metadata = new JsonObject { ["v"] = 2 },
				UpdatedAt = moved.UpdatedAt,
			},
			moved);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteShiftRosterAsync_RemovesTheRow_AndReportsWhetherOneWasThere()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		DateTime now = WholeSecondsNow();
		Guid id = await CreateShiftAsync(dataOperations, groupId, now.AddHours(1), now.AddHours(2), priority: 0, cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.DeleteShiftRosterAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeleteShiftRosterAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetShiftRosterByIdAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetShiftRosterByIdAsync(Guid.Empty, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateShiftRosterAsync_OverlappingAShiftOfTheSameUserInTheGroup_Fails()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		DateTime now = WholeSecondsNow();
		ShiftRosterCreateRequest request = new() { AssignmentGroupId = groupId, UserId = Guid.NewGuid(), StartTime = now, EndTime = now.AddHours(8) };
		_ = await dataOperations.CreateShiftRosterAsync(request, cancellationToken).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => dataOperations.CreateShiftRosterAsync(request with { StartTime = now.AddHours(4), EndTime = now.AddHours(12) }, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.ExclusionViolation, exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteAssignmentGroupAsync_WithAShiftOfTheGroup_Fails()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateAssignmentGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		DateTime now = WholeSecondsNow();
		_ = await CreateShiftAsync(dataOperations, groupId, now, now.AddHours(1), priority: 0, cancellationToken).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => dataOperations.DeleteAssignmentGroupAsync(groupId, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
	}

	/// <summary>The current time without a fraction of a second, which the database stores exactly.</summary>
	private static DateTime WholeSecondsNow()
	{
		DateTime now = DateTime.UtcNow;

		return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
	}

	/// <summary>Creates an assignment group with a unique external identifier and name.</summary>
	private static Task<Guid> CreateAssignmentGroupAsync(IOpsRotaPlusDataOperations dataOperations, CancellationToken cancellationToken)
		=> dataOperations.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = $"sr-{Guid.NewGuid():N}", GroupName = $"Shift round trip {Guid.NewGuid():N}" },
			cancellationToken);

	/// <summary>Creates a shift of a new user in the group.</summary>
	private static Task<Guid> CreateShiftAsync(IOpsRotaPlusDataOperations dataOperations, Guid groupId, DateTime start, DateTime end, int priority, CancellationToken cancellationToken)
		=> dataOperations.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest { AssignmentGroupId = groupId, UserId = Guid.NewGuid(), Priority = priority, StartTime = start, EndTime = end },
			cancellationToken);

	/// <summary>Asserts that two shifts agree in every member; the metadata is compared as JSON.</summary>
	private static void AssertSameShift(ShiftRoster expected, ShiftRoster? actual)
	{
		Assert.NotNull(actual);
		Assert.True(JsonNode.DeepEquals(expected.Metadata, actual.Metadata));
		Assert.Equal(expected with { Metadata = actual.Metadata }, actual);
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
