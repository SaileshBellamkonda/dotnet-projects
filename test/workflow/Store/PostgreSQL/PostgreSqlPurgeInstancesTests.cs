// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves <c>SP_PURGE_INSTANCES</c>'s concurrency safety against a real PostgreSQL container: a terminal instance
/// mid-revival must survive a concurrent purge, mirroring <see cref="PostgreSqlEntityStoreTests"/>'s own race
/// coverage for <c>SP_APPLY_ENTITY_CLEANUP</c>.
/// </summary>
/// <remarks>
/// A purged instance's <c>RUN_STATUS</c> can be stale by the time the delete runs: <c>SP_SEND_MESSAGES</c>'s
/// rewind path makes a <c>'Failed'</c> instance claimable again (sets <c>VISIBLE_AT</c>) without changing
/// <c>RUN_STATUS</c> itself — that transition only happens later, at the revival's own checkpoint. A naive
/// scan-then-delete would not see this, since the field it filters on never moves.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed partial class PostgreSqlPurgeInstancesTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	/// <summary>A creation time before every partition of <c>executions</c>.</summary>
	private static readonly DateTime _uncoveredBeforeFirst = new(1980, 6, 15, 0, 0, 0, DateTimeKind.Utc);

	/// <summary>A creation time inside the first probe partition, <c>1990-01</c>.</summary>
	private static readonly DateTime _coveredByFirstProbe = new(1990, 1, 15, 0, 0, 0, DateTimeKind.Utc);

	private PostgreSqlWorkflowStore _store = null!;

	private IWorkflowStateStore States => _store;

	/// <summary>Gets the seeding surface. Every SPI member is implemented explicitly, so it is only reachable through the interface.</summary>
	private IWorkflowStore Seeder => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"purge-{Guid.NewGuid():N}",
			EnableListenNotify = false,
		};

		_store = new PostgreSqlWorkflowStore(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _store.StopAsync(isForced: true).ConfigureAwait(false);
		await _store.DeleteAsync().ConfigureAwait(false);
		await _store.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstances_ATrulyIdleFailedInstance_IsPurged()
	{
		// The non-racing baseline: the fix's fresh re-check (RUN_STATUS still matching, VISIBLE_AT/LOCK_TOKEN both
		// still NULL) must not exclude the ordinary case it was never meant to touch. SP_CHECKPOINT_WORKFLOW nulls
		// both columns for every terminal status, so a genuinely idle Failed instance always satisfies it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		(string instanceId, DateTime createdAt) = await SeedFailedInstanceAsync(ct).ConfigureAwait(true);

		WorkflowPurgeResult result = await States.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = createdAt.AddMinutes(-1), CreatedTimeTo = createdAt.AddMinutes(1), RuntimeStatus = [WorkflowStatus.Failed] },
			ct).ConfigureAwait(true);

		Assert.Equal(1, result.DeletedInstanceCount);
		Assert.False(await InstanceRowExistsAsync(instanceId, ct).ConfigureAwait(true));
	}

	/// <summary>
	/// The genuinely concurrent proof: a rewind committed by another transaction, in the gap between
	/// <c>SP_PURGE_INSTANCES</c> statement 1 (lock candidates) and statement 2 (fresh re-check), must save the
	/// instance from deletion. Manually holds statement 1's own lock via a raw connection standing in for
	/// "a concurrent <c>SP_SEND_MESSAGES</c> rewind has already locked this row" — a blocked purge call is proven
	/// to actually be blocked (not just slow) by polling <c>pg_locks</c>, not a hopeful delay.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstances_NamingAnInstanceUnderRevival_WaitsAndDeletesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(string instanceId, DateTime createdAt) = await SeedFailedInstanceAsync(ct).ConfigureAwait(true);

		NpgsqlConnection lockHolder = fixture.DataSource.CreateConnection();
		await using (lockHolder.ConfigureAwait(true))
		{
			await lockHolder.OpenAsync(ct).ConfigureAwait(true);
			NpgsqlTransaction lockHolderTx = await lockHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (lockHolderTx.ConfigureAwait(true))
			{
				// Stands in for SP_SEND_MESSAGES's own row lock, taken implicitly by its revival UPDATE.
				NpgsqlCommand lockRow = new("SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID FOR UPDATE", lockHolder, lockHolderTx);
				await using (lockRow.ConfigureAwait(true))
				{
					lockRow.Parameters.AddWithValue("HUB", _store.HubName);
					lockRow.Parameters.AddWithValue("INSTANCE_ID", instanceId);
					await lockRow.ExecuteScalarAsync(ct).ConfigureAwait(true);
				}

				Task<WorkflowPurgeResult> purgeTask = States.PurgeInstancesAsync(
					new WorkflowPurgeFilter { InstanceIds = [instanceId], CreatedTimeFrom = createdAt.AddMinutes(-1), RuntimeStatus = [WorkflowStatus.Failed] },
					ct);

				Assert.True(await WaitForABlockedLockAsync(ct).ConfigureAwait(true), "The purge call never blocked on the held lock — the test setup is not exercising the race it claims to.");

				// The rest of SP_SEND_MESSAGES's rewind path: insert the reviving message, then recompute
				// visibility exactly like the real procedure's own revival branch (RUN_STATUS = 'Failed' AND
				// REVIVES), then commit.
				NpgsqlCommand insertMessage = new(
					"INSERT INTO WORKFLOW.MESSAGES (HUB, TARGET_INSTANCE_ID, PAYLOAD) VALUES (@HUB, @TARGET, @PAYLOAD)",
					lockHolder,
					lockHolderTx);
				await using (insertMessage.ConfigureAwait(true))
				{
					insertMessage.Parameters.AddWithValue("HUB", _store.HubName);
					insertMessage.Parameters.AddWithValue("TARGET", instanceId);
					insertMessage.Parameters.AddWithValue("PAYLOAD", """{"eventType":"ExecutionStarted"}""");
					await insertMessage.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				NpgsqlCommand recomputeVisibility = new(
					"""
					UPDATE WORKFLOW.INSTANCES
					SET PENDING_AT = LEAST(COALESCE(PENDING_AT, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP),
						VISIBLE_AT = LEAST(COALESCE(VISIBLE_AT, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP)
					WHERE HUB = @HUB AND INSTANCE_ID = @TARGET AND RUN_STATUS = 'Failed'
					""",
					lockHolder,
					lockHolderTx);
				await using (recomputeVisibility.ConfigureAwait(true))
				{
					recomputeVisibility.Parameters.AddWithValue("HUB", _store.HubName);
					recomputeVisibility.Parameters.AddWithValue("TARGET", instanceId);
					await recomputeVisibility.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				await lockHolderTx.CommitAsync(ct).ConfigureAwait(true);

				WorkflowPurgeResult result = await purgeTask.ConfigureAwait(true);

				Assert.Equal(0, result.DeletedInstanceCount);
				Assert.True(await InstanceRowExistsAsync(instanceId, ct).ConfigureAwait(true));

				// And the revival is still usable — the point of not trusting the stale scan result.
				WorkflowClaim? claim = await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
				Assert.NotNull(claim);
				Assert.Equal(instanceId, claim.InstanceId);
				Assert.Single(claim.Messages);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstances_ASweepOverALockedInstance_SkipsItWithoutWaiting()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(string instanceId, DateTime createdAt) = await SeedFailedInstanceAsync(ct).ConfigureAwait(true);

		NpgsqlConnection lockHolder = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (lockHolder.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await lockHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand lockRow = new("SELECT 1 FROM workflow.instances WHERE hub = @hub AND instance_id = @id FOR UPDATE", lockHolder, transaction);
				await using (lockRow.ConfigureAwait(true))
				{
					_ = lockRow.Parameters.AddWithValue("hub", _store.HubName);
					_ = lockRow.Parameters.AddWithValue("id", instanceId);
					_ = await lockRow.ExecuteScalarAsync(ct).ConfigureAwait(true);
				}

				WorkflowPurgeResult result = await States.PurgeInstancesAsync(
					new WorkflowPurgeFilter { CreatedTimeFrom = createdAt.AddMinutes(-1), RuntimeStatus = [WorkflowStatus.Failed] },
					ct).WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);

				Assert.Equal(0, result.DeletedInstanceCount);
				await transaction.RollbackAsync(ct).ConfigureAwait(true);
			}
		}

		Assert.True(await InstanceRowExistsAsync(instanceId, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstances_WithMoreBusyOldInstancesThanTheBatch_StillPurgesTheIdleOnes()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertInstanceAsync("busy-1", "Failed", daysOld: 3, visible: true, ct).ConfigureAwait(true);
		await InsertInstanceAsync("busy-2", "Failed", daysOld: 3, visible: true, ct).ConfigureAwait(true);
		await InsertInstanceAsync("idle", "Failed", daysOld: 2, visible: false, ct).ConfigureAwait(true);

		WorkflowPurgeResult result = await States.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = [WorkflowStatus.Failed], Limit = 2 },
			ct).ConfigureAwait(true);

		Assert.Equal(1, result.DeletedInstanceCount);
		Assert.False(await InstanceRowExistsAsync("idle", ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(false, WorkflowStatus.Running)]
	[InlineData(false, WorkflowStatus.Suspended)]
	[InlineData(true, WorkflowStatus.Running)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstances_NeverDeletesAnUnfinishedInstance(bool noStatusFilter, WorkflowStatus status)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertInstanceAsync("live", status.ToString(), daysOld: 1, visible: false, ct).ConfigureAwait(true);

		WorkflowPurgeResult result = await States.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = noStatusFilter ? [] : [status] },
			ct).ConfigureAwait(true);

		Assert.Equal(0, result.DeletedInstanceCount);
		Assert.True(await InstanceRowExistsAsync("live", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgePartitionInstances_KeepsTheLogsOfAnInstanceItSkips()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// A month no other test and no partition uses: the procedure reaches every hub.
		await ExecuteAsync(
			"""
			INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, visible_at)
			VALUES (@hub, 'revived', 'current', '2001-03-05+00', 'Failed', CURRENT_TIMESTAMP),
				(@hub, 'finished', 'current', '2001-03-05+00', 'Completed', NULL),
				(@hub, 'moved-on', 'current', '2001-05-05+00', 'Running', NULL);
			INSERT INTO workflow.log_streams (hub, instance_id, execution_id, execution_created_at)
			VALUES (@hub, 'revived', 'current', '2001-03-05+00'),
				(@hub, 'revived', 'earlier', '2001-03-02+00'),
				(@hub, 'finished', 'current', '2001-03-05+00'),
				(@hub, 'moved-on', 'earlier', '2001-03-02+00');
			""",
			ct).ConfigureAwait(true);

		await ExecuteAsync("CALL workflow.sp_purge_partition_instances('2001-03-01+00', '2001-04-01+00', 100)", ct).ConfigureAwait(true);

		Assert.Equal(
			["revived/current", "revived/earlier"],
			await ReadAsync("SELECT instance_id || '/' || execution_id FROM workflow.log_streams WHERE hub = @hub ORDER BY 1", ct).ConfigureAwait(true));
		Assert.True(await InstanceRowExistsAsync("revived", ct).ConfigureAwait(true));
		Assert.False(await InstanceRowExistsAsync("finished", ct).ConfigureAwait(true));
	}

	private Task InsertInstanceAtAsync(string instanceId, DateTime createdAt, CancellationToken cancellationToken)
		=> ExecuteAsync(
			"""
			INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
			VALUES (@hub, @id, 'current', @created_at, 'Completed')
			""",
			cancellationToken,
			("id", instanceId),
			("created_at", createdAt));

	private Task InsertInstanceAsync(string instanceId, string status, int daysOld, bool visible, CancellationToken cancellationToken)
		=> ExecuteAsync(
			"""
			INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, visible_at)
			VALUES (@hub, @id, 'current', CURRENT_TIMESTAMP - make_interval(days => @days), @status, CASE WHEN @visible THEN CURRENT_TIMESTAMP END)
			""",
			cancellationToken,
			("id", instanceId),
			("status", status),
			("days", daysOld),
			("visible", visible));

	private async Task ExecuteAsync(string sql, CancellationToken cancellationToken, params (string Name, object Value)[] values)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			foreach ((string name, object value) in values)
			{
				_ = command.Parameters.AddWithValue(name, value);
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<List<string>> ReadAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<string> values = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					values.Add(reader.GetString(0));
				}

				return values;
			}
		}
	}

	/// <summary>
	/// Seeds a brand-new instance, claims its start message, and checkpoints it straight to
	/// <see cref="WorkflowStatus.Failed"/> — built without depending on anything but <see cref="IWorkflowStore"/>'s
	/// own already-conformance-tested write path, matching <c>WorkflowStateStoreConformanceTests.SeedCompletedInstanceAsync</c>'s
	/// shape.
	/// </summary>
	private async Task<(string InstanceId, DateTime CreatedAt)> SeedFailedInstanceAsync(CancellationToken cancellationToken)
	{
		string instanceId = $"purge-race-{Guid.NewGuid():N}";
		string executionId = Guid.NewGuid().ToString("N");
		DateTime executionCreatedAt = DateTime.UtcNow;

		await Seeder.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = "PurgeRaceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, cancellationToken).ConfigureAwait(false);

		WorkflowClaim claim = (await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false))!;

		WorkflowSnapshot state = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
			Name = "PurgeRaceTestWorkflow",
			Version = "1.0",
			Status = WorkflowStatus.Failed,
			CreatedTime = executionCreatedAt,
			LastUpdatedTime = DateTime.UtcNow,
			CompletedTime = DateTime.UtcNow,
		};

		await Seeder.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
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

		return (instanceId, executionCreatedAt);
	}

	/// <summary>
	/// Polls <c>pg_locks</c> until a non-granted (waiting) lock appears, or a timeout elapses.
	/// </summary>
	/// <remarks>
	/// The deterministic alternative to a hopeful <c>Task.Delay</c> before asserting a concurrent call is
	/// genuinely blocked, not just slow — the test container has no other concurrent activity, so any waiting
	/// lock observed here is the one the test itself provoked.
	/// </remarks>
	private async Task<bool> WaitForABlockedLockAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			DateTime deadline = DateTime.UtcNow.AddSeconds(10);
			while (DateTime.UtcNow < deadline)
			{
				NpgsqlCommand command = new("SELECT COUNT(*) FROM pg_locks WHERE NOT GRANTED", connection);
				await using (command.ConfigureAwait(false))
				{
					long waiting = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
					if (waiting > 0)
					{
						return true;
					}
				}

				await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(false);
			}

			return false;
		}
	}

	/// <summary>Checks whether an instance row still physically exists.</summary>
	private async Task<bool> InstanceRowExistsAsync(string instanceId, CancellationToken cancellationToken)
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
				command.Parameters.AddWithValue("HUB", _store.HubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				long count = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
				return count > 0;
			}
		}
	}
}
