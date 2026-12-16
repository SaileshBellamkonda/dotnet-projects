// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlPartitionMaintenanceTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EnsurePartitions_CalledWhileAnotherCallCreatesTheSameMonths_RaisesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// A window about eleven years back, which no other test creates: offsets -132 to -129.
		const int MONTHS_BACK = 132;
		const int MONTHS_AHEAD = -129;
		const int CALLERS = 4;

		try
		{
			NpgsqlConnection holder = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
			await using (holder.ConfigureAwait(true))
			{
				NpgsqlTransaction transaction = await holder.BeginTransactionAsync(ct).ConfigureAwait(true);
				await using (transaction.ConfigureAwait(true))
				{
					// The holder has created the months but not committed, so every caller starts while they are still missing.
					await EnsurePartitionsAsync(holder, MONTHS_BACK, MONTHS_AHEAD, ct).ConfigureAwait(true);

					Task[] callers = [.. Enumerable.Range(0, CALLERS).Select(_ => EnsurePartitionsOnNewConnectionAsync(MONTHS_BACK, MONTHS_AHEAD, ct))];
					await WaitForBlockedCallersAsync(CALLERS, ct).ConfigureAwait(true);
					await transaction.CommitAsync(ct).ConfigureAwait(true);

					await Task.WhenAll(callers).ConfigureAwait(true);
				}
			}

			Assert.True(await PartitionExistsAsync("executions", MonthsAgo(MONTHS_BACK), ct).ConfigureAwait(true));
			Assert.True(await PartitionExistsAsync("history", MonthsAgo(MONTHS_BACK), ct).ConfigureAwait(true));
		}
		finally
		{
			for (int months = -MONTHS_AHEAD; months <= MONTHS_BACK; months++)
			{
				await ExecuteAsRoleAsync(null, $"DROP TABLE IF EXISTS workflow.executions_{MonthsAgo(months):yyyy_MM}, workflow.history_{MonthsAgo(months):yyyy_MM}", ct).ConfigureAwait(true);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListDroppablePartitions_WithAChildThatNamesNoMonth_SkipsIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await ExecuteAsRoleAsync(null, "CREATE TABLE workflow.executions_archive PARTITION OF workflow.executions FOR VALUES FROM ('1990-01-01+00') TO ('1990-02-01+00')", ct).ConfigureAwait(true);

		try
		{
			List<string> suffixes = [];
			NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT partition_suffix FROM workflow.fn_list_droppable_partitions(INTERVAL '1 month')");
			await using (command.ConfigureAwait(true))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(true);
				await using (reader.ConfigureAwait(true))
				{
					while (await reader.ReadAsync(ct).ConfigureAwait(true))
					{
						suffixes.Add(reader.GetString(0));
					}
				}
			}

			Assert.DoesNotContain("archive", suffixes);
		}
		finally
		{
			await ExecuteAsRoleAsync(null, "DROP TABLE IF EXISTS workflow.executions_archive", ct).ConfigureAwait(true);
		}
	}

	[Theory]
	[InlineData("NULL")]
	[InlineData("INTERVAL '0'")]
	[InlineData("INTERVAL '-1 month'")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListDroppablePartitions_WithARetentionThatIsNotPositive_IsRefused(string retention)
	{
		// Without an age test, or with one that every month passes, the current and the coming months would be listed.
		CancellationToken ct = TestContext.Current.CancellationToken;

		PostgresException refused = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsRoleAsync(null, $"SELECT * FROM workflow.fn_list_droppable_partitions({retention})", ct)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.InvalidParameterValue, refused.SqlState);
	}

	[Theory]
	[InlineData("ALTER TABLE workflow.executions DETACH PARTITION workflow.executions_1991_01 CONCURRENTLY")]
	[InlineData("ALTER TABLE workflow.executions DETACH PARTITION workflow.executions_1991_01 FINALIZE")]
	[InlineData("DROP TABLE workflow.executions_1991_01")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PartitionDdl_ByARoleWithOnlyTheApplicationGrants_IsRefused(string statement)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsureProbeRolesAsync(ct).ConfigureAwait(true);
		await CreateProbePartitionAsync("1991_01", "1991-01-01", "1991-02-01", ct).ConfigureAwait(true);

		try
		{
			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
				() => ExecuteAsRoleAsync(APPLICATION_ROLE, statement, ct)).ConfigureAwait(true);

			Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
		}
		finally
		{
			await ExecuteAsRoleAsync(null, "DROP TABLE IF EXISTS workflow.executions_1991_01", ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PartitionDdl_ByAMemberOfTheOwnerRole_DetachesFinalizesAndDrops()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsureProbeRolesAsync(ct).ConfigureAwait(true);

		try
		{
			await CreateProbePartitionAsync("1991_02", "1991-02-01", "1991-03-01", ct).ConfigureAwait(true);
			await ExecuteAsRoleAsync(MAINTENANCE_ROLE, "ALTER TABLE workflow.executions DETACH PARTITION workflow.executions_1991_02 CONCURRENTLY", ct).ConfigureAwait(true);
			await ExecuteAsRoleAsync(MAINTENANCE_ROLE, "DROP TABLE workflow.executions_1991_02", ct).ConfigureAwait(true);

			await CreateProbePartitionAsync("1991_03", "1991-03-01", "1991-04-01", ct).ConfigureAwait(true);
			await InterruptDetachAsync("1991_03", ct).ConfigureAwait(true);
			await ExecuteAsRoleAsync(MAINTENANCE_ROLE, "ALTER TABLE workflow.executions DETACH PARTITION workflow.executions_1991_03 FINALIZE", ct).ConfigureAwait(true);
			await ExecuteAsRoleAsync(MAINTENANCE_ROLE, "DROP TABLE workflow.executions_1991_03", ct).ConfigureAwait(true);

			Assert.False(await PartitionExistsAsync("executions", new DateTime(1991, 2, 1, 0, 0, 0, DateTimeKind.Utc), ct).ConfigureAwait(true));
			Assert.False(await PartitionExistsAsync("executions", new DateTime(1991, 3, 1, 0, 0, 0, DateTimeKind.Utc), ct).ConfigureAwait(true));
		}
		finally
		{
			await ExecuteAsRoleAsync(null, "DROP TABLE IF EXISTS workflow.executions_1991_02, workflow.executions_1991_03", ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_AsTheApplicationRole_WithoutAMaintenanceDataSource_ReportsTheRefusal_AndStillRunsTheRestOfTheRound()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime executionCreatedAt = MonthsAgo(18);
		await EnsureProbeRolesAsync(ct).ConfigureAwait(true);
		PostgreSqlWorkflowStore seeder = await CreateStoreAsync(executionCreatedAt, ct).ConfigureAwait(true);
		await using (seeder.ConfigureAwait(true))
		{
			(string instanceId, _) = await SeedFailedInstanceAsync(seeder, executionCreatedAt, ct).ConfigureAwait(true);
			NpgsqlDataSource application = DataSourceFor(APPLICATION_ROLE);
			await using (application.ConfigureAwait(true))
			{
				PostgreSqlWorkflowStore store = new(application, Options.Create(RetentionOptions(executionCreatedAt)), NullLogger<PostgreSqlWorkflowStore>.Instance);
				await using (store.ConfigureAwait(true))
				{
					PartitionMaintenanceRefusedException exception = await Assert.ThrowsAsync<PartitionMaintenanceRefusedException>(
						() => store.RunMaintenanceAsync(ct)).ConfigureAwait(true);

					Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.ProviderErrorCode);
					Assert.Contains("maintenance connection", exception.Message, StringComparison.Ordinal);
					Assert.True(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
					// The purge, which the application role may run, was not given up with the DDL.
					Assert.False(await InstanceRowExistsAsync(seeder.HubName, instanceId, ct).ConfigureAwait(true));
				}
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_WhenFinishingADetachIsRefused_StillDropsAnOrphanedPartition()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsureProbeRolesAsync(ct).ConfigureAwait(true);
		await CreateProbePartitionAsync("1991_04", "1991-04-01", "1991-05-01", ct).ConfigureAwait(true);
		await InterruptDetachAsync("1991_04", ct).ConfigureAwait(true);

		try
		{
			// A table the role of the round owns, and so may drop, under the name of a detached month.
			await ExecuteAsRoleAsync(null, $"CREATE TABLE workflow.executions_1991_05 (id INTEGER); ALTER TABLE workflow.executions_1991_05 OWNER TO {APPLICATION_ROLE}", ct).ConfigureAwait(true);

			NpgsqlDataSource application = DataSourceFor(APPLICATION_ROLE);
			await using (application.ConfigureAwait(true))
			{
				PostgreSqlWorkflowStoreOptions options = new() { HubName = $"partition-maintenance-{Guid.NewGuid():N}", EnableListenNotify = false };
				PostgreSqlWorkflowStore store = new(application, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
				await using (store.ConfigureAwait(true))
				{
					await Assert.ThrowsAsync<PartitionMaintenanceRefusedException>(() => store.RunMaintenanceAsync(ct)).ConfigureAwait(true);
				}
			}

			Assert.False(await PartitionExistsAsync("executions", new DateTime(1991, 5, 1, 0, 0, 0, DateTimeKind.Utc), ct).ConfigureAwait(true));
			Assert.True(await PartitionExistsAsync("executions", new DateTime(1991, 4, 1, 0, 0, 0, DateTimeKind.Utc), ct).ConfigureAwait(true));
		}
		finally
		{
			await ExecuteAsRoleAsync(null, "ALTER TABLE workflow.executions DETACH PARTITION workflow.executions_1991_04 FINALIZE", ct).ConfigureAwait(true);
			await ExecuteAsRoleAsync(null, "DROP TABLE IF EXISTS workflow.executions_1991_04, workflow.executions_1991_05", ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_AsTheApplicationRole_WithARegisteredMaintenanceDataSource_DropsTheExpiredPartition()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime executionCreatedAt = MonthsAgo(19);
		await EnsureProbeRolesAsync(ct).ConfigureAwait(true);
		PostgreSqlWorkflowStore seeder = await CreateStoreAsync(executionCreatedAt, ct).ConfigureAwait(true);
		await using (seeder.ConfigureAwait(true))
		{
			await SeedFailedInstanceAsync(seeder, executionCreatedAt, ct).ConfigureAwait(true);
			PostgreSqlWorkflowStoreOptions retention = RetentionOptions(executionCreatedAt);

			ServiceCollection services = new();
			services.AddSingleton<ILogger<PostgreSqlWorkflowStore>>(NullLogger<PostgreSqlWorkflowStore>.Instance);
			services.AddSingleton(_ => DataSourceFor(APPLICATION_ROLE));
			services.AddPostgreSqlWorkflowStore(options =>
			{
				options.HubName = retention.HubName;
				options.EnableListenNotify = false;
				options.PartitionMonthsBack = retention.PartitionMonthsBack;
				options.PartitionRetention = retention.PartitionRetention;
			});
			services.AddPostgreSqlWorkflowMaintenanceDataSource($"{fixture.ConnectionString};Options=-c role={MAINTENANCE_ROLE}");

			ServiceProvider provider = services.BuildServiceProvider();
			await using (provider.ConfigureAwait(true))
			{
				Assert.True(await provider.GetRequiredService<PostgreSqlWorkflowStore>().RunMaintenanceAsync(ct).ConfigureAwait(true));
			}

			Assert.False(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
			Assert.False(await PartitionExistsAsync("history", executionCreatedAt, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_AnExpiredHistoryMonthWithoutItsExecutionsMonth_IsDropped()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime executionCreatedAt = MonthsAgo(20);

		PostgreSqlWorkflowStore seeder = await CreateStoreAsync(executionCreatedAt, ct).ConfigureAwait(true);
		await using (seeder.ConfigureAwait(true))
		{
			// What a round leaves behind when it ends between the two drops of a month.
			await ExecuteAsRoleAsync(null, $"DROP TABLE workflow.executions_{executionCreatedAt:yyyy_MM}", ct).ConfigureAwait(true);

			// A store that does not create that month again before it looks for expired ones, as in a deployment
			// whose retention is longer than the months it creates behind.
			PostgreSqlWorkflowStoreOptions options = RetentionOptions(executionCreatedAt);
			options.PartitionMonthsBack = 1;
			PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
			await using (store.ConfigureAwait(true))
			{
				await store.RunMaintenanceAsync(ct).ConfigureAwait(true);
			}

			Assert.False(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
			Assert.False(await PartitionExistsAsync("history", executionCreatedAt, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_WhenTheExecutionsDetachFails_LeavesTheHistoryMonthAttached()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime executionCreatedAt = MonthsAgo(21);

		PostgreSqlWorkflowStore seeder = await CreateStoreAsync(executionCreatedAt, ct).ConfigureAwait(true);
		await using (seeder.ConfigureAwait(true))
		{
			NpgsqlDataSource impatient = NpgsqlDataSource.Create($"{fixture.ConnectionString};Options=-c lock_timeout=1s");
			await using (impatient.ConfigureAwait(true))
			{
				PostgreSqlWorkflowStore store = new(impatient, Options.Create(RetentionOptions(executionCreatedAt)), NullLogger<PostgreSqlWorkflowStore>.Instance);
				await using (store.ConfigureAwait(true))
				{
					NpgsqlConnection holder = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
					await using (holder.ConfigureAwait(true))
					{
						NpgsqlTransaction transaction = await holder.BeginTransactionAsync(ct).ConfigureAwait(true);
						await using (transaction.ConfigureAwait(true))
						{
							// The lock a detach needs on the partition, and no reader or writer of it does.
							await ExecuteAsync(holder, $"LOCK TABLE workflow.executions_{executionCreatedAt:yyyy_MM} IN SHARE UPDATE EXCLUSIVE MODE", ct).ConfigureAwait(true);

							await store.RunMaintenanceAsync(ct).ConfigureAwait(true);
						}
					}

					Assert.True(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
					Assert.True(await PartitionExistsAsync("history", executionCreatedAt, ct).ConfigureAwait(true));

					// The month is dropped whole once the lock is gone.
					await store.RunMaintenanceAsync(ct).ConfigureAwait(true);

					Assert.False(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
					Assert.False(await PartitionExistsAsync("history", executionCreatedAt, ct).ConfigureAwait(true));
				}
			}
		}
	}
}
