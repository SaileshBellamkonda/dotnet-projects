// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Characterizes the assignment group reads and writes of <see cref="IOpsRotaPlusDataOperations"/>.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container. The tests state what the store does today, including the behaviour that looks odd, so that a change of
/// the data access code cannot alter it unnoticed. Every test creates its own rows with unique names and looks only at those.
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class AssignmentGroupRoundTripTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateAssignmentGroupAsync_RoundTripsEveryColumn_ThroughEveryRead()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AssignmentGroupCreateRequest request = NewGroup() with { Description = "Database on-call", Metadata = new JsonObject { ["tier"] = 2 }, LastRrIndex = 3 };

		Guid id = await dataOperations.CreateAssignmentGroupAsync(request, cancellationToken).ConfigureAwait(true);
		AssignmentGroup? byId = await dataOperations.GetAssignmentGroupByIdAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(byId);
		Assert.Equal(id, byId.Id);
		Assert.Equal(request.GroupId, byId.GroupId);
		Assert.Equal(request.GroupName, byId.GroupName);
		Assert.Equal("Database on-call", byId.Description);
		Assert.True(JsonNode.DeepEquals(request.Metadata, byId.Metadata));
		Assert.True(byId.IsActive);
		Assert.Equal(3, byId.LastRrIndex);
		Assert.Equal(DateTimeKind.Utc, byId.CreatedAt.Kind);
		Assert.Equal(byId.CreatedAt, byId.UpdatedAt);

		AssertSameGroup(byId, await dataOperations.GetAssignmentGroupByExternalIdAsync(request.GroupId, cancellationToken).ConfigureAwait(true));
		AssertSameGroup(byId, await dataOperations.GetAssignmentGroupByNameAsync(request.GroupName, cancellationToken).ConfigureAwait(true));
		AssertSameGroup(byId, Assert.Single(await dataOperations.GetActiveAssignmentGroupsAsync(cancellationToken).ConfigureAwait(true), group => group.Id == id));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetAssignmentGroup_ForAnUnknownGroup_ReturnsNull_AndAnEmptyIdentifierIsRefused()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Assert.Null(await dataOperations.GetAssignmentGroupByIdAsync(Guid.NewGuid(), cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetAssignmentGroupByExternalIdAsync($"x-{Guid.NewGuid():N}", cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetAssignmentGroupByNameAsync($"x-{Guid.NewGuid():N}", cancellationToken).ConfigureAwait(true));
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.GetAssignmentGroupByIdAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.DeactivateAssignmentGroupAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.DeleteAssignmentGroupAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateAssignmentGroupAsync_ChangesTheGivenFields_AndKeepsTheOthers()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid id = await dataOperations.CreateAssignmentGroupAsync(
			NewGroup() with { Description = "Before", Metadata = new JsonObject { ["v"] = 1 }, LastRrIndex = 1 }, cancellationToken).ConfigureAwait(true);
		AssignmentGroup before = (await dataOperations.GetAssignmentGroupByIdAsync(id, cancellationToken).ConfigureAwait(true))!;

		Assert.True(await dataOperations.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { Id = id, LastRrIndex = 4 }, cancellationToken).ConfigureAwait(true));
		AssignmentGroup advanced = (await dataOperations.GetAssignmentGroupByIdAsync(id, cancellationToken).ConfigureAwait(true))!;
		string externalId = $"x-{Guid.NewGuid():N}";
		string name = $"Renamed {Guid.NewGuid():N}";
		Assert.True(await dataOperations.UpdateAssignmentGroupAsync(
			new AssignmentGroupUpdateRequest { Id = id, GroupId = externalId, GroupName = name, Description = "After", Metadata = new JsonObject { ["v"] = 2 }, IsActive = false },
			cancellationToken).ConfigureAwait(true));
		AssignmentGroup changed = (await dataOperations.GetAssignmentGroupByIdAsync(id, cancellationToken).ConfigureAwait(true))!;

		Assert.True(advanced.UpdatedAt >= before.UpdatedAt);
		AssertSameGroup(before with { LastRrIndex = 4, UpdatedAt = advanced.UpdatedAt }, advanced);
		AssertSameGroup(
			advanced with { GroupId = externalId, GroupName = name, Description = "After", Metadata = new JsonObject { ["v"] = 2 }, IsActive = false, UpdatedAt = changed.UpdatedAt },
			changed);
		Assert.False(await dataOperations.UpdateAssignmentGroupAsync(new AssignmentGroupUpdateRequest { Id = Guid.NewGuid(), LastRrIndex = 1 }, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeactivateAndDeleteAssignmentGroupAsync_ReportWhetherARowWasThere()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid id = await dataOperations.CreateAssignmentGroupAsync(NewGroup(), cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.DeactivateAssignmentGroupAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.DoesNotContain(await dataOperations.GetActiveAssignmentGroupsAsync(cancellationToken).ConfigureAwait(true), group => group.Id == id);
		Assert.False((await dataOperations.GetAssignmentGroupByIdAsync(id, cancellationToken).ConfigureAwait(true))!.IsActive);
		Assert.True(await dataOperations.DeleteAssignmentGroupAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeleteAssignmentGroupAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeactivateAssignmentGroupAsync(id, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateAssignmentGroupAsync_WithATakenExternalIdentifierOrName_Fails()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		AssignmentGroupCreateRequest request = NewGroup();
		_ = await dataOperations.CreateAssignmentGroupAsync(request, cancellationToken).ConfigureAwait(true);

		PostgresException sameId = await Assert.ThrowsAsync<PostgresException>(
			() => dataOperations.CreateAssignmentGroupAsync(NewGroup() with { GroupId = request.GroupId }, cancellationToken)).ConfigureAwait(true);
		PostgresException sameName = await Assert.ThrowsAsync<PostgresException>(
			() => dataOperations.CreateAssignmentGroupAsync(NewGroup() with { GroupName = request.GroupName }, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.UniqueViolation, sameId.SqlState);
		Assert.Equal(PostgresErrorCodes.UniqueViolation, sameName.SqlState);
	}

	/// <summary>An assignment group with a unique external identifier and name.</summary>
	private static AssignmentGroupCreateRequest NewGroup()
	{
		string unique = Guid.NewGuid().ToString("N");

		return new AssignmentGroupCreateRequest { GroupId = $"ag-{unique}", GroupName = $"Assignment {unique}" };
	}

	/// <summary>Asserts that two assignment groups agree in every member; the metadata is compared as JSON.</summary>
	private static void AssertSameGroup(AssignmentGroup expected, AssignmentGroup? actual)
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
