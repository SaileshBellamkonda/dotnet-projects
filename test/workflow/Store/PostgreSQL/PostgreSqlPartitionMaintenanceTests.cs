// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves <c>WORKFLOW.FN_LIST_DROPPABLE_PARTITIONS</c>'s new <c>INSTANCES</c>-aware guard and the paired
/// <c>SP_PURGE_PARTITION_INSTANCES</c>/<c>SP_DELETE_HEADLESS_INSTANCES</c> routines against a real PostgreSQL
/// container: a partition drop must never orphan an <c>INSTANCES</c> row still pointing into its range.
/// </summary>
/// <remarks>
/// Each test targets its own, otherwise-never-used calendar month far enough in the past that no other test in
/// this project's shared container ever creates an execution there — <see cref="PostgreSqlWorkflowStoreConformanceTests.PostgreSqlCollection"/>
/// runs every test class in this project sequentially against one container, but <see cref="PostgreSqlWorkflowStore.RunMaintenanceAsync"/>
/// itself is a cross-hub, database-wide operation, so distinct months are what keeps these tests from ever being
/// able to interfere with each other even if that serialization guarantee ever changed.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every value a statement can bind is a parameter. What is interpolated is DDL and role setup, which take none, built from constants and generated names and dates.")]
public sealed class PostgreSqlPartitionMaintenanceTests(PostgreSqlContainerFixture fixture)
{
	private const string APPLICATION_ROLE = "partition_probe_application";
	private const string MAINTENANCE_ROLE = "partition_probe_maintenance";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_TerminalIdleInstanceInAnOldPartition_PurgesTheInstanceAndDropsThePartition()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime executionCreatedAt = MonthsAgo(14);

		PostgreSqlWorkflowStore store = await CreateStoreAsync(executionCreatedAt, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			(string instanceId, _) = await SeedFailedInstanceAsync(store, executionCreatedAt, ct).ConfigureAwait(true);

			await store.RunMaintenanceAsync(ct).ConfigureAwait(true);

			Assert.False(await InstanceRowExistsAsync(store.HubName, instanceId, ct).ConfigureAwait(true));
			Assert.False(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
			Assert.False(await PartitionExistsAsync("history", executionCreatedAt, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_NonTerminalInstanceInAnOldPartition_LeavesThePartitionAndInstanceInPlace()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime executionCreatedAt = MonthsAgo(15);

		PostgreSqlWorkflowStore store = await CreateStoreAsync(executionCreatedAt, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			// Created but never claimed or checkpointed — RUN_STATUS stays 'Pending' (non-terminal) on both
			// INSTANCES and EXECUTIONS, exactly the case the pre-existing EXECUTIONS-only check already covered.
			string instanceId = $"partition-maintenance-pending-{Guid.NewGuid():N}";
			IWorkflowStore seeder = store;
			await seeder.CreateWorkflowAsync(new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = Guid.NewGuid().ToString("N"),
				ExecutionCreatedAt = executionCreatedAt,
				Name = "PartitionMaintenancePendingTestWorkflow",
				Version = "1.0",
				StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
				DedupeStatuses = [],
			}, ct).ConfigureAwait(true);

			await store.RunMaintenanceAsync(ct).ConfigureAwait(true);

			Assert.True(await InstanceRowExistsAsync(store.HubName, instanceId, ct).ConfigureAwait(true));
			Assert.True(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_TerminalButVisibleInstanceInAnOldPartition_BlocksTheDrop()
	{
		// The case the pre-existing EXECUTIONS-only check could NOT catch: SP_SEND_MESSAGES's rewind path makes a
		// 'Failed' instance claimable again (sets VISIBLE_AT) WITHOUT changing RUN_STATUS — so EXECUTIONS.RUN_STATUS
		// stays 'Failed' (not in the blocking set) even though the instance must not be dropped out from under the
		// pending revival. This is exactly the "pending rewind" scenario FN_LIST_DROPPABLE_PARTITIONS's own header
		// now calls out.
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime executionCreatedAt = MonthsAgo(16);

		PostgreSqlWorkflowStore store = await CreateStoreAsync(executionCreatedAt, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			(string instanceId, _) = await SeedFailedInstanceAsync(store, executionCreatedAt, ct).ConfigureAwait(true);

			await MarkVisibleAsync(store.HubName, instanceId, ct).ConfigureAwait(true);

			await store.RunMaintenanceAsync(ct).ConfigureAwait(true);

			Assert.True(await InstanceRowExistsAsync(store.HubName, instanceId, ct).ConfigureAwait(true));
			Assert.True(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_ALockedInstanceInAnOldPartition_KeepsThePartitionUntilItIsPurged()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime executionCreatedAt = MonthsAgo(17);

		PostgreSqlWorkflowStore store = await CreateStoreAsync(executionCreatedAt, ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			(string instanceId, _) = await SeedFailedInstanceAsync(store, executionCreatedAt, ct).ConfigureAwait(true);

			NpgsqlConnection lockHolder = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
			await using (lockHolder.ConfigureAwait(true))
			{
				NpgsqlTransaction transaction = await lockHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
				await using (transaction.ConfigureAwait(true))
				{
					// The strength a log append takes.
					NpgsqlCommand lockRow = new("SELECT 1 FROM workflow.instances WHERE hub = @hub FOR KEY SHARE", lockHolder, transaction);
					await using (lockRow.ConfigureAwait(true))
					{
						_ = lockRow.Parameters.AddWithValue("hub", store.HubName);
						_ = await lockRow.ExecuteScalarAsync(ct).ConfigureAwait(true);
					}

					await store.RunMaintenanceAsync(ct).WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(true);

					Assert.True(await InstanceRowExistsAsync(store.HubName, instanceId, ct).ConfigureAwait(true));
					Assert.True(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
					await transaction.RollbackAsync(ct).ConfigureAwait(true);
				}
			}

			await store.RunMaintenanceAsync(ct).ConfigureAwait(true);

			Assert.False(await InstanceRowExistsAsync(store.HubName, instanceId, ct).ConfigureAwait(true));
			Assert.False(await PartitionExistsAsync("executions", executionCreatedAt, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_HeadlessInstance_IsDeleted()
	{
		// Simulates an INSTANCES row orphaned by a partition drop that predates SP_PURGE_PARTITION_INSTANCES:
		// CURRENT_EXECUTION_ID never had (or no longer has) a matching EXECUTIONS row at all. Inserted directly —
		// no FK ties the two tables, which is exactly how a real drop leaves this state behind.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hubName = $"partition-maintenance-headless-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStoreOptions options = new() { HubName = hubName, EnableListenNotify = false };
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);

			string instanceId = $"headless-{Guid.NewGuid():N}";
			await InsertHeadlessInstanceAsync(hubName, instanceId, ct).ConfigureAwait(true);

			await store.RunMaintenanceAsync(ct).ConfigureAwait(true);

			Assert.False(await InstanceRowExistsAsync(hubName, instanceId, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_AnOrphanOfACoveredMonth_GoesInTheFirstRoundAndThenOnlyAfterADay()
	{
		// Only a full pass reads the months that have a partition, and a store makes one in its first round and then once every 24 hours.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hubName = $"partition-maintenance-headless-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStoreOptions options = new() { HubName = hubName, EnableListenNotify = false };
		SteppedTimeProvider clock = new();
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance) { TimeProvider = clock };
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);

			string first = $"headless-{Guid.NewGuid():N}";
			await InsertHeadlessInstanceAsync(hubName, first, ct).ConfigureAwait(true);
			await store.RunMaintenanceAsync(ct).ConfigureAwait(true);
			Assert.False(await InstanceRowExistsAsync(hubName, first, ct).ConfigureAwait(true));

			string second = $"headless-{Guid.NewGuid():N}";
			await InsertHeadlessInstanceAsync(hubName, second, ct).ConfigureAwait(true);
			await store.RunMaintenanceAsync(ct).ConfigureAwait(true);
			Assert.True(await InstanceRowExistsAsync(hubName, second, ct).ConfigureAwait(true));

			clock.Advance(TimeSpan.FromHours(23));
			await store.RunMaintenanceAsync(ct).ConfigureAwait(true);
			Assert.True(await InstanceRowExistsAsync(hubName, second, ct).ConfigureAwait(true));

			clock.Advance(TimeSpan.FromHours(1));
			await store.RunMaintenanceAsync(ct).ConfigureAwait(true);
			Assert.False(await InstanceRowExistsAsync(hubName, second, ct).ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData("executions_backup")]
	[InlineData("history_2020_01_copy")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_ATableThatIsNoMonthPartition_SurvivesTheRound(string tableName)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStoreOptions options = new() { HubName = $"maintenance-backup-{Guid.NewGuid():N}", EnableListenNotify = false };
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			NpgsqlCommand create = fixture.DataSource.CreateCommand($"CREATE TABLE workflow.{tableName} (id INTEGER)");
			await using (create.ConfigureAwait(true))
			{
				_ = await create.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
			}

			try
			{
				Assert.True(await store.RunMaintenanceAsync(ct).ConfigureAwait(true));

				NpgsqlCommand exists = fixture.DataSource.CreateCommand("SELECT to_regclass(@name) IS NOT NULL");
				await using (exists.ConfigureAwait(true))
				{
					_ = exists.Parameters.AddWithValue("name", $"workflow.{tableName}");
					Assert.True((bool)(await exists.ExecuteScalarAsync(ct).ConfigureAwait(true))!, $"Maintenance dropped workflow.{tableName}.");
				}
			}
			finally
			{
				NpgsqlCommand drop = fixture.DataSource.CreateCommand($"DROP TABLE IF EXISTS workflow.{tableName}");
				await using (drop.ConfigureAwait(true))
				{
					_ = await drop.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(true);
				}
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_RunsOneRoundAtATime_AndLeavesNoLockBehind()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStoreOptions options = new() { HubName = $"maintenance-lock-{Guid.NewGuid():N}", EnableListenNotify = false };
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);

			// Another session, never the pooled one the store releases its connection to: a session may take its own
			// lock again, which would make both checks below pass whatever the store did.
			NpgsqlConnectionStringBuilder unpooled = new(fixture.ConnectionString) { Pooling = false };
			NpgsqlConnection other = new(unpooled.ConnectionString);
			await using (other.ConfigureAwait(true))
			{
				await other.OpenAsync(ct).ConfigureAwait(true);

				Assert.True(await other.TryAcquireAdvisoryLockAsync(PostgreSqlWorkflowStore.MAINTENANCE_LOCK_KEY, ct).ConfigureAwait(true));
				Assert.False(await store.RunMaintenanceAsync(ct).ConfigureAwait(true));
				Assert.True(await other.ReleaseAdvisoryLockAsync(PostgreSqlWorkflowStore.MAINTENANCE_LOCK_KEY, ct).ConfigureAwait(true));

				Assert.True(await store.RunMaintenanceAsync(ct).ConfigureAwait(true));
				Assert.True(await other.TryAcquireAdvisoryLockAsync(PostgreSqlWorkflowStore.MAINTENANCE_LOCK_KEY, ct).ConfigureAwait(true));
				Assert.True(await other.ReleaseAdvisoryLockAsync(PostgreSqlWorkflowStore.MAINTENANCE_LOCK_KEY, ct).ConfigureAwait(true));
			}
		}
	}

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

	/// <summary>Computes a UTC instant a number of whole months before now, truncated to the start of that month plus one day — safely inside the resulting partition's range regardless of today's day-of-month.</summary>
	private static DateTime MonthsAgo(int months) => new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-months).AddDays(1);

	/// <summary>Builds a store whose <see cref="PostgreSqlWorkflowStoreOptions"/> ensure the partition covering <paramref name="targetExecutionCreatedAt"/> exists and is old enough to be retention-eligible.</summary>
	private async Task<PostgreSqlWorkflowStore> CreateStoreAsync(DateTime targetExecutionCreatedAt, CancellationToken cancellationToken)
	{
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(RetentionOptions(targetExecutionCreatedAt)), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
		return store;
	}

	/// <summary>The options of a store under which the month of <paramref name="targetExecutionCreatedAt"/> exists and is past retention.</summary>
	private static PostgreSqlWorkflowStoreOptions RetentionOptions(DateTime targetExecutionCreatedAt) => new()
	{
		HubName = $"partition-maintenance-{Guid.NewGuid():N}",
		EnableListenNotify = false,
		PartitionMonthsBack = (int)Math.Ceiling((DateTime.UtcNow - targetExecutionCreatedAt).TotalDays / 28) + 1,

		// Comfortably shorter than every target month above (14 months and older) so each is unambiguously eligible.
		PartitionRetention = TimeSpan.FromDays(300),
	};

	/// <summary>A data source whose sessions act as the given role from their start.</summary>
	private NpgsqlDataSource DataSourceFor(string role) => NpgsqlDataSource.Create($"{fixture.ConnectionString};Options=-c role={role}");

	/// <summary>Seeds a new instance, claims its start message, and checkpoints it straight to <see cref="WorkflowStatus.Failed"/> — mirroring <c>PostgreSqlPurgeInstancesTests.SeedFailedInstanceAsync</c>'s shape.</summary>
	private static async Task<(string InstanceId, string ExecutionId)> SeedFailedInstanceAsync(PostgreSqlWorkflowStore store, DateTime executionCreatedAt, CancellationToken cancellationToken)
	{
		string instanceId = $"partition-maintenance-failed-{Guid.NewGuid():N}";
		string executionId = Guid.NewGuid().ToString("N");
		IWorkflowStore seeder = store;

		await seeder.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = "PartitionMaintenanceFailedTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, cancellationToken).ConfigureAwait(false);

		WorkflowClaim claim = (await seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false))!;

		WorkflowSnapshot state = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
			Name = "PartitionMaintenanceFailedTestWorkflow",
			Version = "1.0",
			Status = WorkflowStatus.Failed,
			CreatedTime = executionCreatedAt,
			LastUpdatedTime = DateTime.UtcNow,
			CompletedTime = DateTime.UtcNow,
		};

		await seeder.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(m => m.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = state,
		}, cancellationToken).ConfigureAwait(false);

		return (instanceId, executionId);
	}

	/// <summary>Directly recomputes visibility on a terminal instance, mirroring what <c>SP_SEND_MESSAGES</c>'s rewind path does on revival without touching <c>RUN_STATUS</c>.</summary>
	private async Task MarkVisibleAsync(string hubName, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"UPDATE WORKFLOW.INSTANCES SET VISIBLE_AT = CURRENT_TIMESTAMP WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", hubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Inserts an <c>INSTANCES</c> row directly, with a <c>CURRENT_EXECUTION_ID</c> that has no matching <c>EXECUTIONS</c> row.</summary>
	private async Task InsertHeadlessInstanceAsync(string hubName, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"""
				INSERT INTO WORKFLOW.INSTANCES (HUB, INSTANCE_ID, CURRENT_EXECUTION_ID, CURRENT_EXECUTION_CREATED_AT, RUN_STATUS)
				VALUES (@HUB, @INSTANCE_ID, @EXECUTION_ID, CURRENT_TIMESTAMP, 'Completed')
				""",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", hubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				command.Parameters.AddWithValue("EXECUTION_ID", Guid.NewGuid().ToString("N"));
				await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Checks whether an instance row still physically exists.</summary>
	private async Task<bool> InstanceRowExistsAsync(string hubName, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"SELECT COUNT(*) FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", hubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				long count = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
				return count > 0;
			}
		}
	}

	/// <summary>Checks whether an <c>EXECUTIONS_*</c>/<c>HISTORY_*</c> partition table covering <paramref name="executionCreatedAt"/> still exists.</summary>
	private async Task<bool> PartitionExistsAsync(string parentTable, DateTime executionCreatedAt, CancellationToken cancellationToken)
	{
		string tableName = $"{parentTable}_{executionCreatedAt:yyyy_MM}";

		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new("SELECT TO_REGCLASS(@name)::TEXT", connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("name", $"workflow.{tableName}");
				object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				return result is not (null or DBNull);
			}
		}
	}

	/// <summary>Calls <c>workflow.sp_ensure_partitions</c> for a month window on the given connection.</summary>
	private static async Task EnsurePartitionsAsync(NpgsqlConnection connection, int monthsBack, int monthsAhead, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new("CALL workflow.sp_ensure_partitions(@P_MONTHS_BACK, @P_MONTHS_AHEAD)", connection);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("P_MONTHS_BACK", monthsBack);
			command.Parameters.AddWithValue("P_MONTHS_AHEAD", monthsAhead);
			await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Calls <c>workflow.sp_ensure_partitions</c> on a connection of its own.</summary>
	private async Task EnsurePartitionsOnNewConnectionAsync(int monthsBack, int monthsAhead, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			await EnsurePartitionsAsync(connection, monthsBack, monthsAhead, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Waits until the given number of partition calls wait for a lock.</summary>
	private async Task WaitForBlockedCallersAsync(int callers, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(30));

		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE 'CALL workflow.sp_ensure_partitions(%'");
		await using (command.ConfigureAwait(false))
		{
			while ((long)(await command.ExecuteScalarAsync(timeout.Token).ConfigureAwait(false))! < callers)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token).ConfigureAwait(false);
			}
		}
	}

	/// <summary>
	/// Creates the two probe roles (idempotent): one with the grants the setup guide gives the application, and a
	/// maintenance role that is a member of the owner role.
	/// </summary>
	private Task EnsureProbeRolesAsync(CancellationToken cancellationToken) => ExecuteAsRoleAsync(
		null,
		$$"""
		DO $BODY$
		BEGIN
			IF to_regrole('{{APPLICATION_ROLE}}') IS NULL THEN
				CREATE ROLE {{APPLICATION_ROLE}} NOLOGIN;
			END IF;
			IF to_regrole('{{MAINTENANCE_ROLE}}') IS NULL THEN
				CREATE ROLE {{MAINTENANCE_ROLE}} NOLOGIN;
			END IF;
		END
		$BODY$;
		GRANT USAGE ON SCHEMA core, workflow TO {{APPLICATION_ROLE}};
		GRANT EXECUTE ON ALL ROUTINES IN SCHEMA core, workflow TO {{APPLICATION_ROLE}};
		GRANT goldbull_owner TO {{MAINTENANCE_ROLE}};
		""",
		cancellationToken);

	/// <summary>Creates a throwaway <c>executions</c> partition for one month, owned by the owner role as its parent is.</summary>
	private Task CreateProbePartitionAsync(string suffix, string from, string to, CancellationToken cancellationToken) => ExecuteAsRoleAsync(
		null,
		$"""
		CREATE TABLE workflow.executions_{suffix} PARTITION OF workflow.executions FOR VALUES FROM ('{from}+00') TO ('{to}+00');
		ALTER TABLE workflow.executions_{suffix} OWNER TO goldbull_owner;
		""",
		cancellationToken);

	/// <summary>
	/// Leaves a concurrent detach pending, as a killed process would: a reader of the parent keeps the second phase of
	/// the detach waiting until the statement is cancelled by its timeout.
	/// </summary>
	private async Task InterruptDetachAsync(string suffix, CancellationToken cancellationToken)
	{
		NpgsqlConnection reader = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (reader.ConfigureAwait(false))
		{
			NpgsqlTransaction transaction = await reader.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				NpgsqlCommand read = new("SELECT count(*) FROM workflow.executions", reader);
				await using (read.ConfigureAwait(false))
				{
					await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				}

				NpgsqlConnection detacher = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
				await using (detacher.ConfigureAwait(false))
				{
					await ExecuteAsync(detacher, $"SET ROLE {MAINTENANCE_ROLE}", cancellationToken).ConfigureAwait(false);
					await ExecuteAsync(detacher, "SET statement_timeout = '1s'", cancellationToken).ConfigureAwait(false);

					PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
						() => ExecuteAsync(detacher, $"ALTER TABLE workflow.executions DETACH PARTITION workflow.executions_{suffix} CONCURRENTLY", cancellationToken)).ConfigureAwait(false);
					Assert.Equal(PostgresErrorCodes.QueryCanceled, exception.SqlState);
				}
			}
		}
	}

	/// <summary>Runs one statement on a connection of its own, optionally after <c>SET ROLE</c> to the given role.</summary>
	private async Task ExecuteAsRoleAsync(string? role, string sql, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			if (role is not null)
			{
				await ExecuteAsync(connection, $"SET ROLE {role}", cancellationToken).ConfigureAwait(false);
			}

			await ExecuteAsync(connection, sql, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Runs one statement on the given connection.</summary>
	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
