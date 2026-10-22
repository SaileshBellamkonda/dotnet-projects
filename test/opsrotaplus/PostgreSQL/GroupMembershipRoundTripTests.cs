// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Characterizes the group membership operations of <see cref="IOpsRotaPlusDataOperations"/>.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container. The tests state what the store does today, including the behaviour that looks odd, so that a change of
/// the data access code cannot alter it unnoticed. Every test creates its own rows with unique names and looks only at those.
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GroupMembershipRoundTripTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddUserToGroupAsync_MakesTheUserAMember_AndASecondAddReportsNoChange()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid userId = await CreateUserAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Assert.False(await dataOperations.IsUserInGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true));

		bool added = await dataOperations.AddUserToGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true);
		bool addedAgain = await dataOperations.AddUserToGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true);

		Assert.True(added);
		Assert.False(addedAgain);
		Assert.True(await dataOperations.IsUserInGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true));
		User member = Assert.Single(await dataOperations.GetActiveUsersInGroupAsync(groupId, cancellationToken).ConfigureAwait(true));
		User stored = (await dataOperations.GetUserByIdAsync(userId, cancellationToken).ConfigureAwait(true))!;
		Assert.True(JsonNode.DeepEquals(stored.Metadata, member.Metadata));
		Assert.Equal(stored with { Metadata = member.Metadata }, member);
		Group group = Assert.Single(await dataOperations.GetActiveGroupsForUserAsync(userId, cancellationToken).ConfigureAwait(true));
		Group storedGroup = (await dataOperations.GetGroupByIdAsync(groupId, cancellationToken).ConfigureAwait(true))!;
		Assert.True(JsonNode.DeepEquals(storedGroup.Metadata, group.Metadata));
		Assert.Equal(storedGroup with { Metadata = group.Metadata }, group);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MemberAndGroupLists_AreOrderedByExternalIdentifierAndByName()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string unique = Guid.NewGuid().ToString("N");
		Guid second = await dataOperations.CreateUserAsync(new UserCreateRequest { UserId = $"b-{unique}", Email = "b@example.test" }, cancellationToken).ConfigureAwait(true);
		Guid first = await dataOperations.CreateUserAsync(new UserCreateRequest { UserId = $"a-{unique}", Email = "a@example.test" }, cancellationToken).ConfigureAwait(true);
		Guid secondGroup = await dataOperations.CreateGroupAsync(new GroupCreateRequest { Name = $"b-{unique}" }, cancellationToken).ConfigureAwait(true);
		Guid firstGroup = await dataOperations.CreateGroupAsync(new GroupCreateRequest { Name = $"a-{unique}" }, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.AddUserToGroupAsync(second, secondGroup, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.AddUserToGroupAsync(first, secondGroup, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.AddUserToGroupAsync(second, firstGroup, cancellationToken).ConfigureAwait(true);

		IReadOnlyList<User> members = await dataOperations.GetActiveUsersInGroupAsync(secondGroup, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<Group> groups = await dataOperations.GetActiveGroupsForUserAsync(second, cancellationToken).ConfigureAwait(true);

		Assert.Equal([first, second], members.Select(user => user.Id));
		Assert.Equal([firstGroup, secondGroup], groups.Select(group => group.Id));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RemoveUserFromGroupAsync_EndsTheMembership_AndReportsWhetherThereWasOne()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid userId = await CreateUserAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.AddUserToGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.RemoveUserFromGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.RemoveUserFromGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true));

		Assert.False(await dataOperations.IsUserInGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true));
		Assert.Empty(await dataOperations.GetActiveUsersInGroupAsync(groupId, cancellationToken).ConfigureAwait(true));
		Assert.Empty(await dataOperations.GetActiveGroupsForUserAsync(userId, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnInactiveUser_IsNotListedAsAMember_ButStillListsItsGroups()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid userId = await CreateUserAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.AddUserToGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true);

		_ = await dataOperations.DeactivateUserAsync(userId, cancellationToken).ConfigureAwait(true);

		Assert.Empty(await dataOperations.GetActiveUsersInGroupAsync(groupId, cancellationToken).ConfigureAwait(true));
		Assert.True(await dataOperations.IsUserInGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true));
		Assert.Equal(groupId, Assert.Single(await dataOperations.GetActiveGroupsForUserAsync(userId, cancellationToken).ConfigureAwait(true)).Id);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnInactiveGroup_IsNotListedForTheUser_ButStillListsItsMembers()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid userId = await CreateUserAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.AddUserToGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true);

		_ = await dataOperations.DeactivateGroupAsync(groupId, cancellationToken).ConfigureAwait(true);

		Assert.Empty(await dataOperations.GetActiveGroupsForUserAsync(userId, cancellationToken).ConfigureAwait(true));
		Assert.True(await dataOperations.IsUserInGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true));
		Assert.Equal(userId, Assert.Single(await dataOperations.GetActiveUsersInGroupAsync(groupId, cancellationToken).ConfigureAwait(true)).Id);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeletingTheUser_EndsTheMembership()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid userId = await CreateUserAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.AddUserToGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.DeleteUserAsync(userId, cancellationToken).ConfigureAwait(true));

		Assert.False(await dataOperations.IsUserInGroupAsync(userId, groupId, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddUserToGroupAsync_WithAnUnknownUser_Fails_AndEmptyIdentifiersAreRefused()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => dataOperations.AddUserToGroupAsync(Guid.NewGuid(), groupId, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.AddUserToGroupAsync(Guid.Empty, groupId, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.RemoveUserFromGroupAsync(groupId, Guid.Empty, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.IsUserInGroupAsync(Guid.Empty, groupId, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.GetActiveUsersInGroupAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.GetActiveGroupsForUserAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
	}

	/// <summary>Creates a user with a unique external identifier.</summary>
	private static Task<Guid> CreateUserAsync(IOpsRotaPlusDataOperations dataOperations, CancellationToken cancellationToken)
	{
		string unique = Guid.NewGuid().ToString("N");

		return dataOperations.CreateUserAsync(new UserCreateRequest { UserId = $"u-{unique}", Email = $"{unique}@example.test" }, cancellationToken);
	}

	/// <summary>Creates a group with a unique name.</summary>
	private static Task<Guid> CreateGroupAsync(IOpsRotaPlusDataOperations dataOperations, CancellationToken cancellationToken)
		=> dataOperations.CreateGroupAsync(new GroupCreateRequest { Name = $"g-{Guid.NewGuid():N}" }, cancellationToken);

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
