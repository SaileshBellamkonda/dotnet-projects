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
public sealed partial class PostgreSqlPartitionMaintenanceTests(PostgreSqlContainerFixture fixture)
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
}
