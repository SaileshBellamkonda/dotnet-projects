// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlLockOrderTests
{
	#region Entity cleanup

	/// <summary>
	/// A checkpoint that holds an empty entity's row for its signal makes the cleanup of that entity pass over it without waiting, and
	/// leaves the entity: no message is left for a deleted entity. The checkpoint messages the entity and eight plain
	/// instances, the entity listed last and the plain ones in descending order, and waits at the fifth plain one, which a raw session
	/// holds. The entity sorts before all of them, so the checkpoint has its row by then if it takes its rows in ascending order. To
	/// leave no room for chance, the test also requires that the call holds exactly the four plain instances before the held one and
	/// none after it, which an arbitrary order would produce in about one case in 500.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EntityCleanup_AfterACheckpointLockedTheEntityForItsSignal_SkipsItAndLeavesTheEntityWithItsSignal()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string parent = $"mid-{Guid.NewGuid():N}";
		string entity = EntityInstanceId.Format("alpha", Guid.NewGuid().ToString("N"));
		string targetPrefix = $"zulu-{Guid.NewGuid():N}";
		string[] targets = [.. Enumerable.Range(0, CHECKPOINT_PLAIN_TARGETS).Select(index => $"{targetPrefix}-{index}")];
		await AssertAscendingAsync([entity, parent, .. targets], ct).ConfigureAwait(true);

		WorkflowClaim claim = await CreateAndClaimAsync(parent, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		await SeedEmptyEntityAsync(entity, ct).ConfigureAwait(true);
		foreach (string target in targets)
		{
			await Store.CreateWorkflowAsync(NewCreateRequest(target), ct).ConfigureAwait(true);
		}

		Task? checkpoint = null;
		EntityCleanupApplyResult? result = null;
		bool keyShareFree = false;
		try
		{
			RawSession holder = await OpenSessionAsync(ct).ConfigureAwait(true);
			await using (holder.ConfigureAwait(true))
			{
				// The checkpoint takes the entity (the smallest key), its own row, and the four plain targets before the held one, and then waits.
				await HoldInstanceAsync(holder, targets[4], ct).ConfigureAwait(true);
				DateTime eventAt = PastInstant();
				List<WorkflowOutboundMessage> messages = [.. Enumerable.Reverse(targets).Select(target => EventMessage(target, eventAt)), EntitySignal(entity)];
				Task checkpointCall = Store.CheckpointWorkflowAsync(BuildCheckpoint(claim, workflowMessages: messages, stepMessages: [], customStatus: null), ct);
				checkpoint = checkpointCall;
				int? checkpointBackend = await WaitUntilBlockedAsync(checkpointCall, CHECKPOINT_PROCEDURE, holder.ProcessId, ct).ConfigureAwait(true);
				Assert.True(checkpointBackend is not null, "The checkpoint finished without waiting for the row a raw session holds.");

				string[] free = await FreeInstancesAsync(targets, ct).ConfigureAwait(true);
				Assert.Equal(targets[5..], free);

				// The cleanup finds the row taken, with a lock its own FOR UPDATE conflicts with, and passes over it.
				result = await Entities.ApplyEntityCleanupAsync(new EntityCleanupApplyRequest { InstanceIds = [entity] }, ct)
					.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct).ConfigureAwait(true);

				// Taken now, while the checkpoint holds the row, and judged at the end, after what matters most: a FOR KEY SHARE, which
				// FOR NO KEY UPDATE allows and FOR UPDATE does not, takes the row at once if the checkpoint's lock is the weaker one.
				keyShareFree = await IsFreeAsync(
					"SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id FOR KEY SHARE NOWAIT",
					parameters =>
					{
						_ = parameters.AddWithValue("hub", _hub);
						_ = parameters.AddWithValue("id", entity);
					},
					ct).ConfigureAwait(true);
				await holder.CommitAsync(ct).ConfigureAwait(true);
				await checkpointCall.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct).ConfigureAwait(true);
			}
		}
		finally
		{
			await ObserveAsync(checkpoint).ConfigureAwait(true);
		}

		Assert.DoesNotContain(entity, result!.DeletedInstanceIds, StringComparer.Ordinal);
		Assert.True(await InstanceExistsAsync(entity, ct).ConfigureAwait(true), "The entity was deleted under the signal.");
		Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @hub AND TARGET_INSTANCE_ID = @id", entity, ct).ConfigureAwait(true));
		Assert.True(keyShareFree, "The checkpoint holds the entity row with FOR UPDATE; its signal needs only FOR NO KEY UPDATE.");
	}

	/// <summary>A cleanup that has deleted an empty entity and not yet committed makes a checkpoint's signal wait, and the signal then creates the entity afresh: the message is never left for a deleted entity.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EntityCleanup_BeforeACheckpointReachedTheEntity_LeavesTheSignalWithAnEntity()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string parent = $"mid-{Guid.NewGuid():N}";
		string entity = EntityInstanceId.Format("alpha", Guid.NewGuid().ToString("N"));
		await AssertAscendingAsync(entity, parent, ct).ConfigureAwait(true);

		WorkflowClaim claim = await CreateAndClaimAsync(parent, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		await SeedEmptyEntityAsync(entity, ct).ConfigureAwait(true);
		WorkflowOutboundMessage signal = EntitySignal(entity);
		string signalExecutionId = signal.TargetInstanceBootstrap!.ExecutionId;

		Task? checkpoint = null;
		try
		{
			RawSession cleanup = await OpenSessionAsync(ct).ConfigureAwait(true);
			await using (cleanup.ConfigureAwait(true))
			{
				// The routine itself, inside a transaction that stays open: the entity is deleted, and nothing is committed.
				NpgsqlCommand command = cleanup.CreateCommand("CALL WORKFLOW.SP_APPLY_ENTITY_CLEANUP(@P_HUB, NULL, NULL, NULL, @P_INSTANCE_IDS)");
				await using (command.ConfigureAwait(true))
				{
					_ = command.Parameters.AddWithValue("P_HUB", _hub);
					_ = command.Parameters.AddWithValue("P_INSTANCE_IDS", new[] { entity });
					string[]? deleted = (string[]?)await command.ExecuteScalarAsync(ct).ConfigureAwait(true);
					Assert.Contains(entity, deleted ?? [], StringComparer.Ordinal);
				}

				Task checkpointCall = Store.CheckpointWorkflowAsync(
					BuildCheckpoint(claim, workflowMessages: [signal], stepMessages: [], customStatus: null),
					ct);
				checkpoint = checkpointCall;
				int? backend = await WaitUntilBlockedAsync(checkpointCall, CHECKPOINT_PROCEDURE, cleanup.ProcessId, ct).ConfigureAwait(true);
				Assert.True(backend is not null, "The checkpoint finished without waiting for the cleanup's uncommitted delete of the entity.");

				await cleanup.CommitAsync(ct).ConfigureAwait(true);
				await checkpointCall.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct).ConfigureAwait(true);
			}
		}
		finally
		{
			await ObserveAsync(checkpoint).ConfigureAwait(true);
		}

		// The signal was queued for an entity that exists: the one its own bootstrap created after the cleanup deleted the old one.
		Assert.True(await InstanceExistsAsync(entity, ct).ConfigureAwait(true), "The signal was queued for a deleted entity.");
		Assert.Equal(signalExecutionId, await ScalarStringAsync("SELECT CURRENT_EXECUTION_ID FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id", entity, ct).ConfigureAwait(true));
		Assert.Equal(1L, await CountAsync("SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @hub AND TARGET_INSTANCE_ID = @id", entity, ct).ConfigureAwait(true));
	}

	#endregion

	#region Hub deletion

	/// <summary>
	/// Deleting a hub takes the rows of its instances before it removes anything: while a session that behaves like a checkpoint
	/// holds one instance, the deletion waits for it having deleted nothing, so the instance's execution row is still free to take.
	/// A deletion that emptied the tables first would be holding the execution rows it had deleted and not committed.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_WaitingForAnInstanceRowHeldByACheckpoint_HasDeletedNothingYet()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		HubDeleteOutcome outcome = await DeleteHubWhileACheckpointHoldsAnInstanceAsync(ct).ConfigureAwait(true);

		TestReport.Write(outcome.Describe());
		Assert.True(outcome.ExecutionRowFreeWhileWaiting, "The hub deletion holds execution rows it has deleted while it waits for an instance row: it empties the tables before it takes the instance rows.");
	}

	/// <summary>
	/// A checkpoint holds an instance and then upserts that instance's execution row; the hub is deleted meanwhile. Both calls
	/// finish without a deadlock, because the deletion waits at the instance row, before it has deleted any execution row the
	/// checkpoint needs, and the hub is empty afterwards. Where the deletion empties the tables first, the checkpoint waits for the
	/// execution row the deletion removed and has not committed, while the deletion waits for the instance row the checkpoint holds,
	/// and the server ends one of the two with SQLSTATE 40P01.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_WhileACheckpointHoldsAnInstanceAndThenWritesItsExecution_BothFinishWithoutADeadlockAndTheHubIsEmpty()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		HubDeleteOutcome outcome = await DeleteHubWhileACheckpointHoldsAnInstanceAsync(ct).ConfigureAwait(true);

		TestReport.Write(outcome.Describe());
		Assert.False(outcome.Deadlocked, $"The hub deletion and a checkpoint deadlocked: checkpoint write {outcome.UpsertAbort?.Message}; hub deletion {outcome.DeleteAbort?.Message}");
		Assert.True(outcome.UpsertAbort is null, $"The checkpoint's write to its execution failed: {outcome.UpsertAbort}");
		Assert.True(outcome.DeleteAbort is null, $"The hub deletion failed: {outcome.DeleteAbort}");
		Assert.Equal(0L, outcome.RowsLeft);
	}

	/// <summary>
	/// A writer that creates rows of a hub holds the hub's own row until it commits, so a deletion waits for it and then
	/// removes what it wrote. Without that lock the deletion finishes first and the rows outlive their hub.
	/// </summary>
	[Theory]
	[InlineData("create")]
	[InlineData("send")]
	[InlineData("register")]
	[InlineData("key")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_WhileAWriterOfTheHubIsUncommitted_WaitsForItAndRemovesWhatItWrote(string writer)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RawSession session = await OpenSessionAsync(ct).ConfigureAwait(true);
		await using (session.ConfigureAwait(true))
		{
			await WriteToHubAsync(session, writer, ct).ConfigureAwait(true);

			Task delete = Store.DeleteAsync(ct);
			int? waiting = await WaitUntilBlockedAsync(delete, DELETE_HUB_PROCEDURE, session.ProcessId, ct).ConfigureAwait(true);
			await session.CommitAsync(ct).ConfigureAwait(true);
			await delete.ConfigureAwait(true);

			Assert.True(waiting is not null, "The hub deletion finished while the writer had not committed.");
			Assert.Equal(0L, await CountForHubAsync("""
				SELECT (SELECT count(*) FROM workflow.instances WHERE hub = @hub)
					+ (SELECT count(*) FROM workflow.messages WHERE hub = @hub)
					+ (SELECT count(*) FROM workflow.workers WHERE hub = @hub)
					+ (SELECT count(*) FROM workflow.api_keys WHERE hub_name = @hub AND is_active)
				""", ct).ConfigureAwait(true));
		}
	}

	/// <summary>
	/// A writer that saw the hub's row and finds it gone after waiting for the deletion fails with the hub error and leaves
	/// nothing under the name of the deleted hub.
	/// </summary>
	[Theory]
	[InlineData("create", "SP_CREATE_WORKFLOW")]
	[InlineData("send", SEND_PROCEDURE)]
	[InlineData("logs", "SP_APPEND_LOGS")]
	[InlineData("register", "SP_REGISTER_WORKER")]
	[InlineData("key", "SP_CREATE_API_KEY")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWriterOfAHub_ThatLosesToADeletionOfTheHub_FailsWithTheHubErrorAndLeavesNoRow(string writer, string procedure)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CreateWorkflowRequest existing = NewCreateRequest("hub-existing");
		await Store.CreateWorkflowAsync(existing, ct).ConfigureAwait(true);

		Task? call = null;
		try
		{
			RawSession deletion = await OpenSessionAsync(ct).ConfigureAwait(true);
			await using (deletion.ConfigureAwait(true))
			{
				NpgsqlCommand delete = deletion.CreateCommand("CALL workflow.sp_delete_hub(@hub)");
				await using (delete.ConfigureAwait(true))
				{
					_ = delete.Parameters.AddWithValue("hub", _hub);
					_ = await delete.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				Task write = WriteThroughStoreAsync(writer, existing, ct);
				call = write;
				int? backend = await WaitUntilBlockedAsync(write, procedure, deletion.ProcessId, ct).ConfigureAwait(true);
				Assert.True(backend is not null, "The writer did not wait for the hub deletion.");

				await deletion.CommitAsync(ct).ConfigureAwait(true);
				HubNotFoundException error = await Assert.ThrowsAsync<HubNotFoundException>(() => write.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), ct)).ConfigureAwait(true);
				Assert.Equal("DT003", error.ProviderErrorCode);
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(true);
		}

		Assert.Equal(0L, await CountForHubAsync("""
			SELECT (SELECT count(*) FROM workflow.hubs WHERE name = @hub)
				+ (SELECT count(*) FROM workflow.instances WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.executions WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.history WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.messages WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.log_streams WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.log_entries WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.workers WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.api_keys WHERE hub_name = @hub AND is_active)
			""", ct).ConfigureAwait(true));
	}

	/// <summary>A writer that never saw a row for its hub is not refused: a client need not register the hub before it writes.</summary>
	[Theory]
	[InlineData("create")]
	[InlineData("send")]
	[InlineData("register")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWriterOfAHubWithoutARow_IsNotRefused(string writer)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await Store.DeleteAsync(ct).ConfigureAwait(true);

		await WriteThroughStoreAsync(writer, NewCreateRequest("hub-existing"), ct).ConfigureAwait(true);

		Assert.Equal(1L, await CountForHubAsync("""
			SELECT (SELECT count(*) FROM workflow.instances WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.workers WHERE hub = @hub)
				+ (SELECT count(*) FROM workflow.messages WHERE hub = @hub AND target_instance_id = 'hub-unknown')
			""", ct).ConfigureAwait(true));
	}

	#endregion
}
