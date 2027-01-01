// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>Holds, partitions and history through <see cref="ILogRetentionStore"/>, against a database of the test's own.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a literal of a test.")]
public sealed class LogRetentionStoreTests(LogMgmtPostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const string LOCK = "SELECT pg_advisory_lock(1819240307, 2)";

	private static readonly Guid _application = Guid.Parse("11111111-2222-3333-4444-555555555555");

	private static readonly DateTimeOffset _january = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

	private ScratchDatabase _database = null!;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		await SchemaScripts.InstallLoggingAsync(_database.DataSource, cancellationToken: Token).ConfigureAwait(true);
		await RunAsync(
			"CREATE TABLE logging.logs_2020_01 PARTITION OF logging.logs FOR VALUES FROM ('2020-01-01+00') TO ('2020-02-01+00');"
			+ "CREATE TABLE logging.logs_2020_02 PARTITION OF logging.logs FOR VALUES FROM ('2020-02-01+00') TO ('2020-03-01+00')").ConfigureAwait(true);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _database.DisposeAsync().ConfigureAwait(true);

	[Fact]
	public async Task Hold_IsPlacedReadListedAndReleasedAsync()
	{
		LogRetentionStore store = Store();

		LogHoldPlacement placed = await store.PlaceHoldAsync(_application, _january, _january.AddMonths(1), "case 7", "alice", Token);
		LogLegalHold? read = await store.GetHoldAsync(placed.Hold.Id, Token);

		Assert.Empty(placed.DroppedMonths);
		Assert.Empty(placed.DetachedMonths);
		Assert.Equal(placed.Hold, read);
		Assert.Equal((_application, "case 7", "alice"), (read!.ApplicationId!.Value, read.Reason, read.PlacedBy));
		Assert.Equal((_january, _january.AddMonths(1)), (read.From, read.To));

		Assert.True(await store.ReleaseHoldAsync(placed.Hold.Id, "closed", "bob", Token));
		Assert.False(await store.ReleaseHoldAsync(placed.Hold.Id, "again", "bob", Token));
		Assert.False(await store.ReleaseHoldAsync(Guid.NewGuid(), "unknown", "bob", Token));

		Assert.Empty(await store.ListHoldsAsync(cancellationToken: Token));
		LogLegalHold released = Assert.Single(await store.ListHoldsAsync(includeReleased: true, Token));
		Assert.Equal(("bob", "closed"), (released.ReleasedBy, released.ReleaseReason));
		Assert.NotNull(released.ReleasedAt);
	}

	[Fact]
	public async Task Hold_OfAllApplications_NamesDroppedAndDetachedMonthsAsync()
	{
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_01', 'Dropped', 'retention'); DROP TABLE logging.logs_2020_01");
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_02");

		LogHoldPlacement placed = await Store().PlaceHoldAsync(null, _january, _january.AddMonths(3), "case", "alice", Token);

		Assert.Null(placed.Hold.ApplicationId);
		Assert.Equal([new DateOnly(2020, 1, 1)], placed.DroppedMonths);
		Assert.Equal([new DateOnly(2020, 2, 1)], placed.DetachedMonths);
	}

	[Fact]
	public async Task Hold_WaitsForTheRetentionLockAsync()
	{
		NpgsqlConnection retention = await _database.DataSource.OpenConnectionAsync(Token);
		await using (retention.ConfigureAwait(true))
		{
			await ExecuteAsync(retention, LOCK);

			Task<LogHoldPlacement> placing = Store().PlaceHoldAsync(null, _january, _january.AddDays(1), "case", "alice", Token);
			await Task.Delay(TimeSpan.FromMilliseconds(300), Token);
			Assert.False(placing.IsCompleted);

			await ExecuteAsync(retention, "SELECT pg_advisory_unlock(1819240307, 2)");
			await placing.ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Hold_PastTheLockTimeout_FailsAndIsNotPlacedAsync()
	{
		NpgsqlConnection retention = await _database.DataSource.OpenConnectionAsync(Token);
		await using (retention.ConfigureAwait(true))
		{
			await ExecuteAsync(retention, LOCK);
			LogRetentionStore store = Store(TimeSpan.FromMilliseconds(200));

			TimeoutException exception = await Assert.ThrowsAsync<TimeoutException>(
				() => store.PlaceHoldAsync(null, _january, _january.AddDays(1), "case", "alice", Token));

			Assert.Contains("retention", exception.Message, StringComparison.OrdinalIgnoreCase);
			Assert.Empty(await store.ListHoldsAsync(includeReleased: true, Token));
		}
	}

	[Theory]
	[InlineData("", "alice")]
	[InlineData("case", " ")]
	[InlineData("case", null)]
	public async Task Hold_WithoutATextThatIsNeeded_IsRefusedAsync(string reason, string? actor)
	{
		LogRetentionStore store = Store();

		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.PlaceHoldAsync(null, _january, _january.AddDays(1), reason, actor!, Token));
		await Assert.ThrowsAnyAsync<ArgumentException>(() => store.ReleaseHoldAsync(Guid.NewGuid(), reason, actor!, Token));
	}

	[Fact]
	public async Task Hold_WithAnImpossibleRangeOrTooLongAText_IsRefusedAsync()
	{
		LogRetentionStore store = Store();

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.PlaceHoldAsync(null, _january, _january, "case", "alice", Token));
		await Assert.ThrowsAsync<ArgumentException>(() => store.PlaceHoldAsync(Guid.Empty, _january, _january.AddDays(1), "case", "alice", Token));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.PlaceHoldAsync(null, _january, _january.AddDays(1), new string('r', 1001), "alice", Token));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.PlaceHoldAsync(null, _january, _january.AddDays(1), "case", new string('a', 256), Token));
	}

	[Fact]
	public async Task Partitions_AndHistory_AreReportedAsync()
	{
		LogRetentionStore store = Store();
		await store.PlaceHoldAsync(null, _january, _january.AddDays(1), "case", "alice", Token);
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_02', 'DetachStarted', 'retention')");

		IReadOnlyList<LogPartitionStatus> partitions = await store.ListPartitionsAsync(Token);
		LogPartitionHistoryEntry entry = Assert.Single(await store.ListHistoryAsync(Token));

		LogPartitionStatus january = partitions.Single(static partition => partition.Name == "logs_2020_01");
		Assert.Equal((_january, _january.AddMonths(1)), (january.From, january.To));
		Assert.True(january is { IsHeld: true, IsDetached: false, IsDetachPending: false, IsIndexed: true, SizeBytes: > 0 });
		Assert.False(partitions.Single(static partition => partition.Name == "logs_2020_02").IsHeld);
		Assert.Equal(("logs_2020_02", LogPartitionAction.DetachStarted, "retention"), (entry.PartitionName, entry.Action, entry.Actor));
		Assert.Equal((_january.AddMonths(1), _january.AddMonths(2)), (entry.From, entry.To));
	}

	[Fact]
	public async Task Host_OnADatabaseOfTheSearchVersion_RefusesOnlyTheRetentionRegistrationAsync()
	{
		ScratchDatabase older = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token);
		await using (older.ConfigureAwait(true))
		{
			await SchemaScripts.InstallLoggingAsync(older.DataSource, 3, Token);
			using SchemaCheckHost writing = new(older.DataSource, static services =>
			{
				services.AddLogManagementPostgreSqlInfrastructure();
				services.AddLogManagementPostgreSqlQuery();
			});
			using SchemaCheckHost retaining = new(older.DataSource, static services => services.AddLogManagementPostgreSqlRetention());

			await writing.StartAsync(Token);
			InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => retaining.StartAsync(Token));

			Assert.Contains("retention", exception.Message, StringComparison.Ordinal);
		}
	}

	private LogRetentionStore Store(TimeSpan? holdLockTimeout = null) => new(_database.DataSource, holdLockTimeout ?? TimeSpan.FromSeconds(10));

	private async Task RunAsync(string sql) => await SchemaScripts.RunAsync(_database.DataSource, sql, Token).ConfigureAwait(true);

	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(true))
		{
			_ = await command.ExecuteNonQueryAsync(Token).ConfigureAwait(true);
		}
	}
}
