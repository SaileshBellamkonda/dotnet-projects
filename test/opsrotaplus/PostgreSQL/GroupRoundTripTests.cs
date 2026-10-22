// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Characterizes the group reads and writes of <see cref="IOpsRotaPlusDataOperations"/>.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container. The tests state what the store does today, including the behaviour that looks odd, so that a change of
/// the data access code cannot alter it unnoticed. Every test creates its own rows with unique names and looks only at those.
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GroupRoundTripTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateGroupAsync_RoundTripsEveryColumn_ThroughEveryRead()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		GroupCreateRequest request = NewGroup() with { Description = "Primary responders", Metadata = new JsonObject { ["region"] = "eu" } };

		Guid id = await dataOperations.CreateGroupAsync(request, cancellationToken).ConfigureAwait(true);
		Group? byId = await dataOperations.GetGroupByIdAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(byId);
		Assert.Equal(id, byId.Id);
		Assert.Equal(request.Name, byId.Name);
		Assert.Equal("Primary responders", byId.Description);
		Assert.True(JsonNode.DeepEquals(request.Metadata, byId.Metadata));
		Assert.True(byId.IsActive);
		Assert.Equal(DateTimeKind.Utc, byId.CreatedAt.Kind);
		Assert.Equal(byId.CreatedAt, byId.UpdatedAt);

		AssertSameGroup(byId, await dataOperations.GetGroupByNameAsync(request.Name, cancellationToken).ConfigureAwait(true));
		AssertSameGroup(byId, Assert.Single(await dataOperations.GetActiveGroupsAsync(cancellationToken).ConfigureAwait(true), group => group.Id == id));
		Assert.Contains(id, await dataOperations.GetActiveGroupIdsAsync(cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateGroupAsync_Inactive_WithoutADescription_IsReadButNotListed()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Guid id = await dataOperations.CreateGroupAsync(NewGroup() with { IsActive = false }, cancellationToken).ConfigureAwait(true);
		Group? stored = await dataOperations.GetGroupByIdAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(stored);
		Assert.Null(stored.Description);
		Assert.False(stored.IsActive);
		Assert.DoesNotContain(id, await dataOperations.GetActiveGroupIdsAsync(cancellationToken).ConfigureAwait(true));
		Assert.DoesNotContain(await dataOperations.GetActiveGroupsAsync(cancellationToken).ConfigureAwait(true), group => group.Id == id);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetGroup_ForAnUnknownGroup_ReturnsNull_AlsoForTheEmptyIdentifier()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Assert.Null(await dataOperations.GetGroupByIdAsync(Guid.NewGuid(), cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetGroupByIdAsync(Guid.Empty, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetGroupByNameAsync($"g-{Guid.NewGuid():N}", cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateGroupAsync_ChangesTheGivenFields_KeepsTheOthers_AndClearsOnRequest()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid id = await dataOperations.CreateGroupAsync(NewGroup() with { Description = "Before", Metadata = new JsonObject { ["v"] = 1 } }, cancellationToken).ConfigureAwait(true);
		Group before = (await dataOperations.GetGroupByIdAsync(id, cancellationToken).ConfigureAwait(true))!;
		string name = $"g-{Guid.NewGuid():N}";

		Assert.True(await dataOperations.UpdateGroupAsync(new GroupUpdateRequest { Id = id, Name = name }, cancellationToken).ConfigureAwait(true));
		Group renamed = (await dataOperations.GetGroupByIdAsync(id, cancellationToken).ConfigureAwait(true))!;
		Assert.True(await dataOperations.UpdateGroupAsync(
			new GroupUpdateRequest { Id = id, ClearDescription = true, Metadata = new JsonObject { ["v"] = 2 }, IsActive = false },
			cancellationToken).ConfigureAwait(true));
		Group changed = (await dataOperations.GetGroupByIdAsync(id, cancellationToken).ConfigureAwait(true))!;

		Assert.True(renamed.UpdatedAt >= before.UpdatedAt);
		AssertSameGroup(before with { Name = name, UpdatedAt = renamed.UpdatedAt }, renamed);
		Assert.Equal(name, changed.Name);
		Assert.Null(changed.Description);
		Assert.True(JsonNode.DeepEquals(new JsonObject { ["v"] = 2 }, changed.Metadata));
		Assert.False(changed.IsActive);
		Assert.False(await dataOperations.UpdateGroupAsync(new GroupUpdateRequest { Id = Guid.NewGuid(), Name = $"g-{Guid.NewGuid():N}" }, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeactivateAndDeleteGroupAsync_ReportWhetherARowWasThere()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid id = await dataOperations.CreateGroupAsync(NewGroup(), cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.DeactivateGroupAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.True(await dataOperations.DeactivateGroupAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.DoesNotContain(id, await dataOperations.GetActiveGroupIdsAsync(cancellationToken).ConfigureAwait(true));
		Assert.True(await dataOperations.DeleteGroupAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeleteGroupAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeactivateGroupAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetGroupByIdAsync(id, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateGroupAsync_WithTheNameOfAnotherGroup_Fails_EvenWhenThatOneIsInactive()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		GroupCreateRequest request = NewGroup() with { IsActive = false };
		_ = await dataOperations.CreateGroupAsync(request, cancellationToken).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => dataOperations.CreateGroupAsync(request, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
	}

	/// <summary>A group with a unique name.</summary>
	private static GroupCreateRequest NewGroup() => new() { Name = $"g-{Guid.NewGuid():N}" };

	/// <summary>Asserts that two groups agree in every member; the metadata is compared as JSON.</summary>
	private static void AssertSameGroup(Group expected, Group? actual)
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
