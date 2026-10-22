// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Characterizes the user reads and writes of <see cref="IOpsRotaPlusDataOperations"/>.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container. The tests state what the store does today, including the behaviour that looks odd, so that a change of
/// the data access code cannot alter it unnoticed. Every test creates its own rows with unique names and looks only at those.
/// </remarks>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class UserRoundTripTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateUserAsync_RoundTripsEveryColumn_ThroughEveryRead()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		UserCreateRequest request = NewUser() with { FullName = "Ada Lovelace", Phone = "+10000000000", Metadata = new JsonObject { ["team"] = "ops", ["tags"] = new JsonArray(1, 2) } };

		Guid id = await dataOperations.CreateUserAsync(request, cancellationToken).ConfigureAwait(true);
		User? byId = await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(byId);
		Assert.Equal(id, byId.Id);
		Assert.Equal(request.UserId, byId.UserId);
		Assert.Equal("Ada Lovelace", byId.FullName);
		Assert.Equal(request.Email, byId.Email);
		Assert.Equal("+10000000000", byId.Phone);
		Assert.True(JsonNode.DeepEquals(request.Metadata, byId.Metadata));
		Assert.True(byId.IsActive);
		Assert.Equal(DateTimeKind.Utc, byId.CreatedAt.Kind);
		Assert.Equal(DateTimeKind.Utc, byId.UpdatedAt.Kind);
		Assert.Equal(byId.CreatedAt, byId.UpdatedAt);

		AssertSameUser(byId, await dataOperations.GetUserByExternalIdAsync(request.UserId, cancellationToken).ConfigureAwait(true));
		AssertSameUser(byId, Assert.Single(await dataOperations.GetUsersByIdsAsync([id], cancellationToken).ConfigureAwait(true)));
		AssertSameUser(byId, Assert.Single(await dataOperations.GetActiveUsersAsync(cancellationToken).ConfigureAwait(true), user => user.Id == id));
		Assert.Contains(id, await dataOperations.GetActiveUserIdsAsync(cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateUserAsync_WithoutAFullNameAndPhone_ReadsThemAsNull()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Guid id = await dataOperations.CreateUserAsync(NewUser() with { IsActive = false }, cancellationToken).ConfigureAwait(true);
		User? stored = await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(stored);
		Assert.Null(stored.FullName);
		Assert.Null(stored.Phone);
		Assert.False(stored.IsActive);
		Assert.True(JsonNode.DeepEquals(new JsonObject(), stored.Metadata));
		Assert.DoesNotContain(id, await dataOperations.GetActiveUserIdsAsync(cancellationToken).ConfigureAwait(true));
		Assert.DoesNotContain(await dataOperations.GetActiveUsersAsync(cancellationToken).ConfigureAwait(true), user => user.Id == id);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetUsersByIdsAsync_ReturnsOnlyTheRequestedUsers_InactiveOnesIncluded()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid active = await dataOperations.CreateUserAsync(NewUser(), cancellationToken).ConfigureAwait(true);
		Guid inactive = await dataOperations.CreateUserAsync(NewUser() with { IsActive = false }, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.CreateUserAsync(NewUser(), cancellationToken).ConfigureAwait(true);

		IReadOnlyList<User> found = await dataOperations.GetUsersByIdsAsync([active, inactive, Guid.NewGuid()], cancellationToken).ConfigureAwait(true);
		IReadOnlyList<User> none = await dataOperations.GetUsersByIdsAsync([], cancellationToken).ConfigureAwait(true);

		Assert.Equal(new[] { active, inactive }.Order(), found.Select(user => user.Id).Order());
		Assert.Empty(none);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetUserByExternalIdAsync_PrefersTheActiveUserOfAReusedIdentifier()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		UserCreateRequest request = NewUser();
		Guid first = await dataOperations.CreateUserAsync(request, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = first, IsActive = false }, cancellationToken).ConfigureAwait(true);
		Guid second = await dataOperations.CreateUserAsync(request, cancellationToken).ConfigureAwait(true);

		User? found = await dataOperations.GetUserByExternalIdAsync(request.UserId, cancellationToken).ConfigureAwait(true);

		Assert.Equal(second, found?.Id);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetUserByExternalIdAsync_WithoutAnActiveUser_ReturnsTheOneUpdatedLast()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		UserCreateRequest request = NewUser();
		Guid first = await dataOperations.CreateUserAsync(request, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = first, IsActive = false }, cancellationToken).ConfigureAwait(true);
		Guid second = await dataOperations.CreateUserAsync(request, cancellationToken).ConfigureAwait(true);
		_ = await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = second, IsActive = false }, cancellationToken).ConfigureAwait(true);

		User? found = await dataOperations.GetUserByExternalIdAsync(request.UserId, cancellationToken).ConfigureAwait(true);

		Assert.Equal(second, found?.Id);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LookupByExternalId_OfInactiveUsersToo_CanUseAnIndex()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(true);
		await using (connection.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				// With sequential scans priced out, the plan names an index only when one can serve the predicate.
				NpgsqlCommand command = new(
					"SET LOCAL enable_seqscan = off; EXPLAIN SELECT id FROM core.users WHERE user_id = 'nobody' ORDER BY is_active DESC, updated_at DESC LIMIT 1",
					connection,
					transaction);
				await using (command.ConfigureAwait(true))
				{
					List<string> plan = [];
					NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(true);
					await using (reader.ConfigureAwait(true))
					{
						while (await reader.ReadAsync(cancellationToken).ConfigureAwait(true))
						{
							plan.Add(reader.GetString(0));
						}
					}

					Assert.Contains(plan, line => line.Contains("idx_users_external_id", StringComparison.Ordinal));
				}
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetUser_ForAnUnknownUser_ReturnsNull()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Assert.Null(await dataOperations.GetUserByIdAsync(Guid.NewGuid(), cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetUserByExternalIdAsync($"u-{Guid.NewGuid():N}", cancellationToken).ConfigureAwait(true));
		await Assert.ThrowsAsync<ArgumentException>(() => dataOperations.GetUserByIdAsync(Guid.Empty, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateUserAsync_ChangesTheGivenFields_AndKeepsTheOthers()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		UserCreateRequest request = NewUser() with { FullName = "Before", Phone = "+10000000000", Metadata = new JsonObject { ["v"] = 1 } };
		Guid id = await dataOperations.CreateUserAsync(request, cancellationToken).ConfigureAwait(true);
		User before = (await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true))!;

		bool updated = await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = id, FullName = "After" }, cancellationToken).ConfigureAwait(true);
		User after = (await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true))!;

		Assert.True(updated);
		Assert.True(after.UpdatedAt >= before.UpdatedAt);
		AssertSameUser(before with { FullName = "After", UpdatedAt = after.UpdatedAt }, after);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateUserAsync_WritesEveryUpdatableColumn_AndClearsOnRequest()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid id = await dataOperations.CreateUserAsync(NewUser() with { FullName = "Before", Phone = "+10000000000" }, cancellationToken).ConfigureAwait(true);
		string email = $"{Guid.NewGuid():N}@example.test";

		Assert.True(await dataOperations.UpdateUserAsync(
			new UserUpdateRequest { Id = id, Email = email, Phone = "+10000000001", Metadata = new JsonObject { ["v"] = 2 }, IsActive = false },
			cancellationToken).ConfigureAwait(true));
		User changed = (await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true))!;
		Assert.True(await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = id, ClearFullName = true, ClearPhone = true }, cancellationToken).ConfigureAwait(true));
		User cleared = (await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true))!;

		Assert.Equal(email, changed.Email);
		Assert.Equal("+10000000001", changed.Phone);
		Assert.Equal("Before", changed.FullName);
		Assert.True(JsonNode.DeepEquals(new JsonObject { ["v"] = 2 }, changed.Metadata));
		Assert.False(changed.IsActive);
		Assert.Null(cleared.FullName);
		Assert.Null(cleared.Phone);
		Assert.Equal(email, cleared.Email);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UpdateUserAsync_WritesTheExternalIdentifierWhenGiven_AndRefusesOneAnActiveUserHolds()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		UserCreateRequest other = NewUser();
		_ = await dataOperations.CreateUserAsync(other, cancellationToken).ConfigureAwait(true);
		Guid id = await dataOperations.CreateUserAsync(NewUser(), cancellationToken).ConfigureAwait(true);
		string externalId = $"u-{Guid.NewGuid():N}";

		Assert.True(await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = id, UserId = externalId }, cancellationToken).ConfigureAwait(true));
		Assert.True(await dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = id, FullName = "After" }, cancellationToken).ConfigureAwait(true));

		Assert.Equal(externalId, (await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true))!.UserId);
		Assert.Equal(id, (await dataOperations.GetUserByExternalIdAsync(externalId, cancellationToken).ConfigureAwait(true))?.Id);

		PostgresException duplicate = await Assert.ThrowsAsync<PostgresException>(
			() => dataOperations.UpdateUserAsync(new UserUpdateRequest { Id = id, UserId = other.UserId }, cancellationToken)).ConfigureAwait(true);
		Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeactivateUserAsync_RemovesTheUserFromTheActiveLists()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid id = await dataOperations.CreateUserAsync(NewUser(), cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.DeactivateUserAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.True(await dataOperations.DeactivateUserAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeactivateUserAsync(Guid.NewGuid(), cancellationToken).ConfigureAwait(true));

		Assert.False((await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true))!.IsActive);
		Assert.DoesNotContain(id, await dataOperations.GetActiveUserIdsAsync(cancellationToken).ConfigureAwait(true));
		Assert.DoesNotContain(await dataOperations.GetActiveUsersAsync(cancellationToken).ConfigureAwait(true), user => user.Id == id);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteUserAsync_RemovesTheRow_AndReportsWhetherOneWasThere()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Guid id = await dataOperations.CreateUserAsync(NewUser(), cancellationToken).ConfigureAwait(true);

		Assert.True(await dataOperations.DeleteUserAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.False(await dataOperations.DeleteUserAsync(id, cancellationToken).ConfigureAwait(true));
		Assert.Null(await dataOperations.GetUserByIdAsync(id, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateUserAsync_WithTheExternalIdentifierOfAnActiveUser_Fails()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		UserCreateRequest request = NewUser();
		_ = await dataOperations.CreateUserAsync(request, cancellationToken).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => dataOperations.CreateUserAsync(NewUser() with { UserId = request.UserId }, cancellationToken)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.UniqueViolation, exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateUserAsync_WithTheExternalIdentifierOfAnInactiveUser_Succeeds()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		UserCreateRequest request = NewUser();
		Guid first = await dataOperations.CreateUserAsync(request with { IsActive = false }, cancellationToken).ConfigureAwait(true);

		Guid second = await dataOperations.CreateUserAsync(request, cancellationToken).ConfigureAwait(true);

		Assert.NotEqual(first, second);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateUserAsync_WithTheEmailOfAnotherUser_Succeeds()
	{
		IOpsRotaPlusDataOperations dataOperations = CreateDataOperations();
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		UserCreateRequest request = NewUser();
		Guid first = await dataOperations.CreateUserAsync(request, cancellationToken).ConfigureAwait(true);

		Guid second = await dataOperations.CreateUserAsync(NewUser() with { Email = request.Email }, cancellationToken).ConfigureAwait(true);

		Assert.NotEqual(first, second);
	}

	/// <summary>A user with a unique external identifier and email address.</summary>
	private static UserCreateRequest NewUser()
	{
		string unique = Guid.NewGuid().ToString("N");

		return new UserCreateRequest { UserId = $"u-{unique}", Email = $"{unique}@example.test" };
	}

	/// <summary>Asserts that two users agree in every member; the metadata is compared as JSON.</summary>
	private static void AssertSameUser(User expected, User? actual)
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
