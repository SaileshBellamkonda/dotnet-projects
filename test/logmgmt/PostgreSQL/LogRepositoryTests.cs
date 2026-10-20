// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves <see cref="LogRepository"/> persists single and binary-COPY batch writes to a real <c>logging.logs</c> table,
/// that every level the gRPC service can emit passes the table's level constraint, that one constraint violation
/// rejects the entire batch (the reason the gRPC service validates entries before writing), that an entry is stored as
/// its instant whatever its offset, and that a month without a partition is created and written once.
/// </summary>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LogRepositoryTests(LogMgmtPostgreSqlContainerFixture fixture)
{
	private const string MISSING_NEXT_MONTH_PARTITION = """
		DO $$
		BEGIN
			EXECUTE format('DROP TABLE IF EXISTS logging.%I',
				'logs_' || to_char(date_trunc('month', now() AT TIME ZONE 'UTC') + INTERVAL '1 month', 'YYYY_MM'));
		END
		$$
		""";

	private static readonly string[] StoreLevels = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteAsync_WithABatch_StoresEveryEntryWithItsLevelAndProperties()
	{
		Guid applicationId = Guid.NewGuid();
		LogRepository repository = CreateRepository();
		List<LogEntry> entries = [.. StoreLevels.Select(level => CreateEntry(applicationId, level, $"message-{level}"))];
		entries[0].Properties["user"] = "u-1";

		await repository.WriteAsync(entries, TestContext.Current.CancellationToken).ConfigureAwait(true);

		List<(string Level, string Message, string? User)> stored = await ReadAsync(applicationId).ConfigureAwait(true);
		Assert.Equal(StoreLevels.Length, stored.Count);
		Assert.Equal(StoreLevels, stored.Select(row => row.Level).OrderBy(level => Array.IndexOf(StoreLevels, level)));
		Assert.Equal("u-1", stored.Single(row => row.Level == "Trace").User);
		Assert.Equal("message-Error", stored.Single(row => row.Level == "Error").Message);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteAsync_WithASingleEntry_StoresIt()
	{
		Guid applicationId = Guid.NewGuid();
		LogRepository repository = CreateRepository();

		await repository.WriteAsync(CreateEntry(applicationId, "Warning", "single"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		(string Level, string Message, string? User) row = Assert.Single(await ReadAsync(applicationId).ConfigureAwait(true));
		Assert.Equal(("Warning", "single"), (row.Level, row.Message));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteAsync_WithAnEmptyBatch_StoresNothingAndDoesNotThrow()
	{
		await CreateRepository().WriteAsync([], TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteAsync_WhenOneEntryViolatesAConstraint_RejectsTheWholeBatch()
	{
		Guid applicationId = Guid.NewGuid();
		LogRepository repository = CreateRepository();
		List<LogEntry> entries =
		[
			CreateEntry(applicationId, "Information", "valid"),
			CreateEntry(applicationId, "7", "invalid level"),
		];

		await Assert.ThrowsAsync<PostgresException>(() => repository.WriteAsync(entries, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Empty(await ReadAsync(applicationId).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(null, null)]
	[InlineData("repository", null)]
	[InlineData(null, "data")]
	[InlineData("repository", "data")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddLogManagementPostgreSqlInfrastructure_ResolvesARepositoryOverTheDataSourceTheKeysSelect(string? serviceKey, string? dataSourceKey)
	{
		// The data source the keys do not select points at a port nothing listens on, so a write only succeeds
		// when the repository was built over the selected one.
		await using NpgsqlDataSource unusable = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Timeout=1;Pooling=false");
		ServiceCollection services = new();
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		if (dataSourceKey is null)
		{
			services.AddSingleton(fixture.DataSource);
			services.AddKeyedSingleton("unrelated", unusable);
		}
		else
		{
			services.AddKeyedSingleton(dataSourceKey, fixture.DataSource);
			services.AddSingleton(unusable);
		}

		services.AddLogManagementPostgreSqlInfrastructure(serviceKey, dataSourceKey);
		await using ServiceProvider provider = services.BuildServiceProvider();
		ILogRepository repository = serviceKey is null
			? provider.GetRequiredService<ILogRepository>()
			: provider.GetRequiredKeyedService<ILogRepository>(serviceKey);
		Guid applicationId = Guid.NewGuid();

		await repository.WriteAsync(CreateEntry(applicationId, "Error", "via di"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Single(await ReadAsync(applicationId).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteAsync_WithATimestampOffsetFromUtc_StoresTheSameInstant(bool asBatch)
	{
		Guid applicationId = Guid.NewGuid();
		// Whole seconds: PostgreSQL keeps microseconds, DateTimeOffset keeps more.
		DateTimeOffset timestamp = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ToOffset(new TimeSpan(5, 30, 0));
		LogEntry entry = CreateEntry(applicationId, "Information", "offset", timestamp);

		await WriteAsync(CreateRepository(), entry, asBatch).ConfigureAwait(true);

		Assert.Equal(entry.Timestamp.UtcDateTime, await ReadTimestampAsync(applicationId).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteAsync_ForAMonthWithoutAPartition_CreatesItAndStoresTheEntryOnce(bool asBatch)
	{
		// Next month is inside the window the repository ensures and no other test writes an entry into it.
		await ExecuteAsync(MISSING_NEXT_MONTH_PARTITION).ConfigureAwait(true);
		Guid applicationId = Guid.NewGuid();
		DateTime utcNow = DateTime.UtcNow;
		DateTimeOffset nextMonth = new DateTimeOffset(utcNow.Year, utcNow.Month, 10, 0, 0, 0, TimeSpan.Zero).AddMonths(1);
		LogEntry entry = CreateEntry(applicationId, "Information", "next month", nextMonth);

		await WriteAsync(CreateRepository(), entry, asBatch).ConfigureAwait(true);

		Assert.Single(await ReadAsync(applicationId).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteAsync_ForAMonthOutsideTheWindow_StillFails(bool asBatch)
	{
		LogEntry entry = CreateEntry(Guid.NewGuid(), "Information", "too old", DateTimeOffset.UtcNow.AddYears(-5));

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => WriteAsync(CreateRepository(), entry, asBatch)).ConfigureAwait(true);

		Assert.Equal("23514", exception.SqlState);
		Assert.Null(exception.ConstraintName);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WriteAsync_WithAnInvalidLevel_FailsWithoutCreatingPartitions(bool asBatch)
	{
		// A failed CHECK has the SQLSTATE of a missing partition. Had the repository taken it for one, the partition
		// removed here would be back.
		await ExecuteAsync(MISSING_NEXT_MONTH_PARTITION).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => WriteAsync(CreateRepository(), CreateEntry(Guid.NewGuid(), "7", "invalid level"), asBatch)).ConfigureAwait(true);

		Assert.Equal("chk_logs_level", exception.ConstraintName);
		Assert.True(await IsNextMonthMissingAsync().ConfigureAwait(true), "The repository created partitions for a constraint violation.");
		await ExecuteAsync("CALL logging.sp_ensure_partitions()").ConfigureAwait(true);
	}

	private static Task WriteAsync(LogRepository repository, LogEntry entry, bool asBatch) => asBatch
		? repository.WriteAsync([entry], TestContext.Current.CancellationToken)
		: repository.WriteAsync(entry, TestContext.Current.CancellationToken);

	private async Task ExecuteAsync(string sql)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<bool> IsNextMonthMissingAsync()
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"SELECT to_regclass('logging.logs_' || to_char(date_trunc('month', now() AT TIME ZONE 'UTC') + INTERVAL '1 month', 'YYYY_MM')) IS NULL");
		await using (command.ConfigureAwait(false))
		{
			return (bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		}
	}

	private async Task<DateTime> ReadTimestampAsync(Guid applicationId)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT TIMESTAMP FROM LOGGING.LOGS WHERE APPLICATION_ID = @APPLICATION_ID");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("APPLICATION_ID", applicationId);

			return Assert.IsType<DateTime>(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
		}
	}

	private static LogEntry CreateEntry(Guid applicationId, string level, string message, DateTimeOffset? timestamp = null) => new()
	{
		ApplicationId = applicationId,
		Timestamp = timestamp ?? DateTimeOffset.UtcNow,
		Level = level,
		Message = message
	};

	private LogRepository CreateRepository() => new(fixture.DataSource, NullLogger<LogRepository>.Instance);

	private async Task<List<(string Level, string Message, string? User)>> ReadAsync(Guid applicationId)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT LEVEL, MESSAGE, PROPERTIES -> 'user' FROM LOGGING.LOGS WHERE APPLICATION_ID = @APPLICATION_ID");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("APPLICATION_ID", applicationId);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<(string, string, string?)> rows = [];
				while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))
				{
					rows.Add((reader.GetString(0), reader.GetString(1), await reader.IsDBNullAsync(2, TestContext.Current.CancellationToken).ConfigureAwait(false) ? null : reader.GetString(2)));
				}

				return rows;
			}
		}
	}
}
