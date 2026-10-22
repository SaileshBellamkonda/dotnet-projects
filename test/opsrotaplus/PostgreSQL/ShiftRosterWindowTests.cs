// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Transactions;

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves which shifts the window queries of <see cref="IOpsRotaPlusDataOperations"/> return, and that a bound or a
/// shift time means the same instant whatever its <see cref="DateTime.Kind"/>.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL container, through a data source whose session time zone is not UTC: a value sent without a
/// time zone would be read in that zone and move by hours. Every test builds its own groups and users.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShiftRosterWindowTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	private static readonly DateTime _windowStart = new(2031, 3, 10, 0, 0, 0, DateTimeKind.Utc);
	private static readonly DateTime _windowEnd = new(2031, 3, 11, 0, 0, 0, DateTimeKind.Utc);

	/// <summary>The shifts around the window, as hours relative to its start. The window is 24 hours long.</summary>
	private static readonly (string Name, int From, int To)[] _shifts =
	[
		("starts before and ends inside", -2, 1),
		("starts inside and ends after", 23, 26),
		("contains the window", -3, 27),
		("inside", 6, 8),
		("ends at the window start", -2, 0),
		("starts at the window end", 24, 26),
		("starts after the window", 25, 26),
	];

	private static readonly string[] _overlapping = ["contains the window", "inside", "starts before and ends inside", "starts inside and ends after"];

	[Theory]
	[InlineData(DateTimeKind.Utc)]
	[InlineData(DateTimeKind.Local)]
	[InlineData(DateTimeKind.Unspecified)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetShiftRostersByAssignmentGroupAsync_ReturnsTheShiftsThatOverlapTheWindow(DateTimeKind kind)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = CreateDataSource();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);
			Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
			Dictionary<Guid, string> names = [];
			foreach ((string name, int from, int to) in _shifts)
			{
				Guid id = await CreateShiftAsync(dataOperations, groupId, Guid.NewGuid(), _windowStart.AddHours(from), _windowStart.AddHours(to), cancellationToken).ConfigureAwait(true);
				names.Add(id, name);
			}

			IReadOnlyList<ShiftRoster> shifts = await dataOperations.GetShiftRostersByAssignmentGroupAsync(
				groupId, As(_windowStart, kind), As(_windowEnd, kind), cancellationToken).ConfigureAwait(true);

			Assert.Equal(_overlapping, shifts.Select(shift => names[shift.Id]).Order(StringComparer.Ordinal));
		}
	}

	[Theory]
	[InlineData(DateTimeKind.Utc)]
	[InlineData(DateTimeKind.Local)]
	[InlineData(DateTimeKind.Unspecified)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetShiftRostersByUserAsync_ReturnsTheShiftsThatOverlapTheWindow(DateTimeKind kind)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = CreateDataSource();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);
			Guid userId = Guid.NewGuid();
			Dictionary<Guid, string> names = [];
			foreach ((string name, int from, int to) in _shifts)
			{
				// One group per shift: a user's shifts may not overlap within a group.
				Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
				Guid id = await CreateShiftAsync(dataOperations, groupId, userId, _windowStart.AddHours(from), _windowStart.AddHours(to), cancellationToken).ConfigureAwait(true);
				names.Add(id, name);
			}

			IReadOnlyList<ShiftRoster> shifts = await dataOperations.GetShiftRostersByUserAsync(
				userId, As(_windowStart, kind), As(_windowEnd, kind), cancellationToken).ConfigureAwait(true);

			Assert.Equal(_overlapping, shifts.Select(shift => names[shift.Id]).Order(StringComparer.Ordinal));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WindowQueries_WithAnEndBeforeTheStart_ReturnNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = CreateDataSource();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);
			Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
			Guid userId = Guid.NewGuid();
			_ = await CreateShiftAsync(dataOperations, groupId, userId, _windowStart.AddHours(-3), _windowEnd.AddHours(3), cancellationToken).ConfigureAwait(true);

			Assert.Empty(await dataOperations.GetShiftRostersByAssignmentGroupAsync(groupId, _windowEnd, _windowStart, cancellationToken).ConfigureAwait(true));
			Assert.Empty(await dataOperations.GetShiftRostersByUserAsync(userId, _windowEnd, _windowStart, cancellationToken).ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData(DateTimeKind.Utc)]
	[InlineData(DateTimeKind.Local)]
	[InlineData(DateTimeKind.Unspecified)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetFutureShiftsForGroupAsync_ReturnsTheShiftsThatStartBeforeTheBound(DateTimeKind kind)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = CreateDataSource();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);
			Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
			DateTime now = DateTime.UtcNow;
			DateTime toDate = now.AddDays(10);
			_ = await CreateShiftAsync(dataOperations, groupId, Guid.NewGuid(), now.AddHours(-1), now.AddHours(1), cancellationToken).ConfigureAwait(true);
			Guid inside = await CreateShiftAsync(dataOperations, groupId, Guid.NewGuid(), now.AddDays(1), now.AddDays(2), cancellationToken).ConfigureAwait(true);
			Guid endsAfter = await CreateShiftAsync(dataOperations, groupId, Guid.NewGuid(), toDate.AddHours(-1), toDate.AddHours(2), cancellationToken).ConfigureAwait(true);
			_ = await CreateShiftAsync(dataOperations, groupId, Guid.NewGuid(), toDate.AddHours(1), toDate.AddHours(2), cancellationToken).ConfigureAwait(true);

			IReadOnlyList<ShiftRoster> shifts = await dataOperations.GetFutureShiftsForGroupAsync(groupId, As(toDate, kind), cancellationToken).ConfigureAwait(true);

			Assert.Equal([inside, endsAfter], shifts.Select(shift => shift.Id));
		}
	}

	[Theory]
	[InlineData(DateTimeKind.Local)]
	[InlineData(DateTimeKind.Unspecified)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateAndUpdate_StoreTheInstantOfANonUtcTime(DateTimeKind kind)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = CreateDataSource();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);
			Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);
			Guid id = await CreateShiftAsync(dataOperations, groupId, Guid.NewGuid(), As(_windowStart, kind), As(_windowEnd, kind), cancellationToken).ConfigureAwait(true);
			ShiftRoster? created = await dataOperations.GetShiftRosterByIdAsync(id, cancellationToken).ConfigureAwait(true);

			bool updated = await dataOperations.UpdateShiftRosterAsync(
				new ShiftRosterUpdateRequest { Id = id, StartTime = As(_windowStart.AddHours(1), kind), EndTime = As(_windowEnd.AddHours(1), kind) },
				cancellationToken).ConfigureAwait(true);
			ShiftRoster? changed = await dataOperations.GetShiftRosterByIdAsync(id, cancellationToken).ConfigureAwait(true);

			Assert.Equal(_windowStart, created?.StartTime);
			Assert.Equal(_windowEnd, created?.EndTime);
			Assert.True(updated);
			Assert.Equal(_windowStart.AddHours(1), changed?.StartTime);
			Assert.Equal(_windowEnd.AddHours(1), changed?.EndTime);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetCurrentShiftsForGroupAsync_AtTheHandoverInstant_ReturnsTheIncomingShiftOnly()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlDataSource dataSource = CreateDataSource();
		await using (dataSource.ConfigureAwait(true))
		{
			IOpsRotaPlusDataOperations dataOperations = CreateDataOperations(dataSource);
			Guid groupId = await CreateGroupAsync(dataOperations, cancellationToken).ConfigureAwait(true);

			// One ambient transaction, never completed: CURRENT_TIMESTAMP is the same instant in every statement of it.
			using TransactionScope scope = new(
				TransactionScopeOption.Required,
				new TransactionOptions { IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted },
				TransactionScopeAsyncFlowOption.Enabled);
			DateTime handover = await ReadTransactionTimeAsync(dataSource, cancellationToken).ConfigureAwait(true);
			_ = await CreateShiftAsync(dataOperations, groupId, Guid.NewGuid(), handover.AddHours(-8), handover, cancellationToken).ConfigureAwait(true);
			Guid incoming = await CreateShiftAsync(dataOperations, groupId, Guid.NewGuid(), handover, handover.AddHours(8), cancellationToken).ConfigureAwait(true);

			IReadOnlyList<ShiftRoster> current = await dataOperations.GetCurrentShiftsForGroupAsync(groupId, cancellationToken).ConfigureAwait(true);

			Assert.Equal(handover, await ReadTransactionTimeAsync(dataSource, cancellationToken).ConfigureAwait(true));
			Assert.Equal([incoming], current.Select(shift => shift.Id));
		}
	}

	private static async Task<DateTime> ReadTransactionTimeAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand("SELECT CURRENT_TIMESTAMP");
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				_ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
				return reader.GetDateTime(0);
			}
		}
	}

	/// <summary>Expresses a UTC instant in the given kind; an unspecified time is read as UTC by the store.</summary>
	private static DateTime As(DateTime utc, DateTimeKind kind)
		=> kind == DateTimeKind.Local ? utc.ToLocalTime() : DateTime.SpecifyKind(utc, kind);

	private NpgsqlDataSource CreateDataSource()
	{
		NpgsqlConnectionStringBuilder connectionString = new(fixture.ConnectionString) { Timezone = "America/New_York" };
		return new NpgsqlDataSourceBuilder(connectionString.ConnectionString).Build();
	}

	private static Task<Guid> CreateGroupAsync(IOpsRotaPlusDataOperations dataOperations, CancellationToken cancellationToken)
	{
		string unique = $"window-{Guid.NewGuid():N}";
		return dataOperations.CreateAssignmentGroupAsync(new AssignmentGroupCreateRequest { GroupId = unique, GroupName = unique }, cancellationToken);
	}

	private static Task<Guid> CreateShiftAsync(IOpsRotaPlusDataOperations dataOperations, Guid groupId, Guid userId, DateTime start, DateTime end, CancellationToken cancellationToken)
		=> dataOperations.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest { AssignmentGroupId = groupId, UserId = userId, StartTime = start, EndTime = end },
			cancellationToken);

	private static IOpsRotaPlusDataOperations CreateDataOperations(NpgsqlDataSource dataSource)
	{
		ServiceCollection services = [];
		services.AddSingleton(dataSource);
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddOpsRotaPlusPostgreSQL();

		return services.BuildServiceProvider().GetRequiredService<IOpsRotaPlusDataOperations>();
	}
}
