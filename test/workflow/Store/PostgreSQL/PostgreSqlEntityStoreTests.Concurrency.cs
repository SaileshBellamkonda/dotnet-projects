// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlEntityStoreTests
{
	/// <summary>
	/// A cleanup that meets an entity another transaction holds, as <c>SP_SEND_MESSAGES</c> does before it queues a signal,
	/// passes over it without waiting, and a later one finds the signal and leaves the entity.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_RacingAConcurrentSend_SkipsTheEntityAndKeepsTheSignal()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string emptied = EntityInstanceId.Format("racing-concurrent", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(emptied, state: null, exists: false).ConfigureAwait(true);

		NpgsqlConnection lockHolder = fixture.DataSource.CreateConnection();
		await using (lockHolder.ConfigureAwait(true))
		{
			await lockHolder.OpenAsync(ct).ConfigureAwait(true);
			NpgsqlTransaction lockHolderTx = await lockHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (lockHolderTx.ConfigureAwait(true))
			{
				// Stands in for SP_SEND_MESSAGES's own lock step, which the procedure takes before its message insert.
				NpgsqlCommand lockRow = new("SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID FOR UPDATE", lockHolder, lockHolderTx);
				await using (lockRow.ConfigureAwait(true))
				{
					lockRow.Parameters.AddWithValue("HUB", _store.HubName);
					lockRow.Parameters.AddWithValue("INSTANCE_ID", emptied);
					await lockRow.ExecuteScalarAsync(ct).ConfigureAwait(true);
				}

				EntityCleanupApplyResult skipped = await Entities.ApplyEntityCleanupAsync(new EntityCleanupApplyRequest { InstanceIds = [emptied] }, ct)
					.WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);
				Assert.Empty(skipped.DeletedInstanceIds);

				// The rest of SP_SEND_MESSAGES: insert the message, recompute the
				// target's visibility exactly like the real procedure's own recompute does, then commit.
				NpgsqlCommand insertMessage = new(
					"INSERT INTO WORKFLOW.MESSAGES (HUB, TARGET_INSTANCE_ID, PAYLOAD) VALUES (@HUB, @TARGET, @PAYLOAD)",
					lockHolder,
					lockHolderTx);
				await using (insertMessage.ConfigureAwait(true))
				{
					insertMessage.Parameters.AddWithValue("HUB", _store.HubName);
					insertMessage.Parameters.AddWithValue("TARGET", emptied);
					insertMessage.Parameters.AddWithValue("PAYLOAD", """{"eventType":"EventRaised","name":"add"}""");
					await insertMessage.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				NpgsqlCommand recomputeVisibility = new(
					"""
					UPDATE WORKFLOW.INSTANCES
					SET PENDING_AT = LEAST(COALESCE(PENDING_AT, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP),
						VISIBLE_AT = LEAST(COALESCE(VISIBLE_AT, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP)
					WHERE HUB = @HUB AND INSTANCE_ID = @TARGET
					""",
					lockHolder,
					lockHolderTx);
				await using (recomputeVisibility.ConfigureAwait(true))
				{
					recomputeVisibility.Parameters.AddWithValue("HUB", _store.HubName);
					recomputeVisibility.Parameters.AddWithValue("TARGET", emptied);
					await recomputeVisibility.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				await lockHolderTx.CommitAsync(ct).ConfigureAwait(true);

				EntityCleanupApplyResult result = await Entities.ApplyEntityCleanupAsync(new EntityCleanupApplyRequest { InstanceIds = [emptied] }, ct).ConfigureAwait(true);

				Assert.DoesNotContain(emptied, result.DeletedInstanceIds, StringComparer.Ordinal);
				Assert.True(await InstanceRowExistsAsync(emptied, ct).ConfigureAwait(true));

				WorkflowClaim? claim = await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
				Assert.NotNull(claim);
				Assert.Equal(emptied, claim.InstanceId);
				Assert.Single(claim.Messages);
			}
		}
	}

	/// <summary>
	/// The other direction: a real, concurrent <c>SP_SEND_MESSAGES</c> call that loses the lock race to a cleanup
	/// call already in flight must silently skip the vanished target, rather than inserting a message that would
	/// otherwise sit orphaned forever (nothing scans <c>MESSAGES</c> for a target with no <c>INSTANCES</c> row).
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_RacingAConcurrentCleanupThatWins_SilentlySkipsTheVanishedTarget()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string emptied = EntityInstanceId.Format("racing-cleanup-wins", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(emptied, state: null, exists: false).ConfigureAwait(true);

		NpgsqlConnection cleanupHolder = fixture.DataSource.CreateConnection();
		await using (cleanupHolder.ConfigureAwait(true))
		{
			await cleanupHolder.OpenAsync(ct).ConfigureAwait(true);
			NpgsqlTransaction cleanupTx = await cleanupHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (cleanupTx.ConfigureAwait(true))
			{
				// Runs SP_APPLY_ENTITY_CLEANUP's full body (lock + fresh re-check + delete) but withholds the
				// commit, so it keeps holding the row lock statement 1 acquired.
				NpgsqlCommand applyCleanup = new("CALL WORKFLOW.SP_APPLY_ENTITY_CLEANUP(@P_HUB, @P_EMPTY_IDLE_WINDOW, @P_LIMIT, NULL)", cleanupHolder, cleanupTx);
				await using (applyCleanup.ConfigureAwait(true))
				{
					applyCleanup.Parameters.AddWithValue("P_HUB", _store.HubName);
					applyCleanup.Parameters.AddWithValue("P_EMPTY_IDLE_WINDOW", DBNull.Value);
					applyCleanup.Parameters.AddWithValue("P_LIMIT", DBNull.Value);
					await applyCleanup.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				Task sendTask = Seeder.SendMessagesAsync(
					[new WorkflowOutboundMessage { TargetInstanceId = emptied, Payload = """{"eventType":"EventRaised","name":"add"}""" }],
					ct);

				Assert.True(await WaitForABlockedLockAsync(ct).ConfigureAwait(true), "The send call never blocked on the held lock — the test setup is not exercising the race it claims to.");

				await cleanupTx.CommitAsync(ct).ConfigureAwait(true);
				await sendTask.ConfigureAwait(true);

				Assert.False(await InstanceRowExistsAsync(emptied, ct).ConfigureAwait(true));
				Assert.False(await MessageExistsForTargetAsync(emptied, ct).ConfigureAwait(true));
			}
		}
	}

	/// <summary>
	/// The same race for a message that carries a bootstrap, which every signal from outside a workflow does: the send
	/// must wait for a cleanup that already holds the row, and then create the entity afresh. Without that lock the
	/// message is inserted while the cleanup cannot see it, and the instance is deleted from beneath it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_WithABootstrap_RacingACleanupHoldingTheRow_CreatesTheEntityAfresh()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string emptied = EntityInstanceId.Format("racing-bootstrap", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(emptied, state: null, exists: false).ConfigureAwait(true);

		NpgsqlConnection cleanupHolder = fixture.DataSource.CreateConnection();
		await using (cleanupHolder.ConfigureAwait(true))
		{
			await cleanupHolder.OpenAsync(ct).ConfigureAwait(true);
			NpgsqlTransaction cleanupTx = await cleanupHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (cleanupTx.ConfigureAwait(true))
			{
				// Stands in for SP_APPLY_ENTITY_CLEANUP's first statement: the candidate is locked, not yet deleted.
				NpgsqlCommand lockRow = new("SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID FOR UPDATE", cleanupHolder, cleanupTx);
				await using (lockRow.ConfigureAwait(true))
				{
					lockRow.Parameters.AddWithValue("HUB", _store.HubName);
					lockRow.Parameters.AddWithValue("INSTANCE_ID", emptied);
					await lockRow.ExecuteScalarAsync(ct).ConfigureAwait(true);
				}

				Task sendTask = Seeder.SendMessagesAsync(
					[
						new WorkflowOutboundMessage
						{
							TargetInstanceId = emptied,
							Payload = """{"eventType":"EventRaised","name":"add"}""",
							TargetInstanceBootstrap = new WorkflowInstanceBootstrap
							{
								ExecutionId = Guid.NewGuid().ToString("N"),
								ExecutionCreatedAt = DateTime.UtcNow,
								Name = "racing-bootstrap",
								Version = string.Empty,
							},
						},
					],
					ct);

				Assert.True(await WaitForABlockedLockAsync(ct).ConfigureAwait(true), "The send call never blocked on the held lock — the test setup is not exercising the race it claims to.");

				// The rest of the cleanup: delete everything it can see, the instance row last.
				NpgsqlCommand delete = new(
					"""
					DELETE FROM WORKFLOW.HISTORY WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID;
					DELETE FROM WORKFLOW.EXECUTIONS WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID;
					DELETE FROM WORKFLOW.MESSAGES WHERE HUB = @HUB AND TARGET_INSTANCE_ID = @INSTANCE_ID;
					DELETE FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID;
					""",
					cleanupHolder,
					cleanupTx);
				await using (delete.ConfigureAwait(true))
				{
					delete.Parameters.AddWithValue("HUB", _store.HubName);
					delete.Parameters.AddWithValue("INSTANCE_ID", emptied);
					await delete.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				await cleanupTx.CommitAsync(ct).ConfigureAwait(true);
				await sendTask.ConfigureAwait(true);

				Assert.True(await InstanceRowExistsAsync(emptied, ct).ConfigureAwait(true), "The message was queued against an instance that no longer exists.");

				WorkflowClaim? claim = await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
				Assert.NotNull(claim);
				Assert.Equal(emptied, claim.InstanceId);
				Assert.Single(claim.Messages);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ConcurrentSendsToOverlappingEntitySetsInDifferentOrders_NeverDeadlock()
	{
		// SP_SEND_MESSAGES locks entity targets in ascending INSTANCE_ID order specifically to prevent this: two
		// concurrent calls locking the same two rows in opposite orders is the textbook deadlock shape.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string a = EntityInstanceId.Format("deadlock-a", Guid.NewGuid().ToString("N"));
		string b = EntityInstanceId.Format("deadlock-b", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(a, state: """{"v":1}""", exists: true).ConfigureAwait(true);
		await SeedEntityAsync(b, state: """{"v":1}""", exists: true).ConfigureAwait(true);

		for (int iteration = 0; iteration < 25; iteration++)
		{
			Task sendAThenB = Seeder.SendMessagesAsync(
				[
					new WorkflowOutboundMessage { TargetInstanceId = a, Payload = """{"eventType":"EventRaised","name":"x"}""" },
					new WorkflowOutboundMessage { TargetInstanceId = b, Payload = """{"eventType":"EventRaised","name":"x"}""" },
				],
				ct);
			Task sendBThenA = Seeder.SendMessagesAsync(
				[
					new WorkflowOutboundMessage { TargetInstanceId = b, Payload = """{"eventType":"EventRaised","name":"x"}""" },
					new WorkflowOutboundMessage { TargetInstanceId = a, Payload = """{"eventType":"EventRaised","name":"x"}""" },
				],
				ct);

			await Task.WhenAll(sendAThenB, sendBThenA).ConfigureAwait(true);
		}
	}
}
