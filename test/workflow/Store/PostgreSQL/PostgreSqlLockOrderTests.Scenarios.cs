// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlLockOrderTests
{
	#region Scenarios

	/// <summary>
	/// Sends one message to a key that does not exist yet and one to an existing key that a raw session holds, so that the call
	/// passes the first and waits at the second; creates the first key meanwhile; and optionally has another session take it. In
	/// that case the holder of the second key lets go, so that the call finds the key it passed taken by another transaction,
	/// discards its first attempt and starts over, and the scenario looks at the rows while the call waits for that key.
	/// </summary>
	private async Task<LateKeyOutcome> SendWhileAKeyAppearsAsync(bool anotherTransactionHoldsTheKey, CancellationToken cancellationToken)
	{
		string lateKey = $"alpha-{Guid.NewGuid():N}";
		string heldKey = $"zulu-{Guid.NewGuid():N}";
		await AssertAscendingAsync(lateKey, heldKey, cancellationToken).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(NewCreateRequest(heldKey), cancellationToken).ConfigureAwait(false);
		Visibility heldBefore = await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false);
		DateTime eventAt = PastInstant();

		Visibility lateBefore;
		Exception? abort = null;
		BlockedObservation? whileBlocked = null;
		Task? call = null;
		try
		{
			RawSession holder = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
			await using (holder.ConfigureAwait(false))
			{
				await HoldInstanceAsync(holder, heldKey, cancellationToken).ConfigureAwait(false);

				Task send = Store.SendMessagesAsync([EventMessage(lateKey, eventAt), EventMessage(heldKey, eventAt)], cancellationToken);
				call = send;
				int? backend = await WaitUntilBlockedAsync(send, SEND_PROCEDURE, holder.ProcessId, cancellationToken).ConfigureAwait(false);
				Assert.True(backend is not null, "The send finished without waiting for the row a raw session holds: it never reached its ordered locks.");

				// The key appears while the send waits at the larger one: created, committed, and then maybe taken by another session.
				await Store.CreateWorkflowAsync(NewCreateRequest(lateKey), cancellationToken).ConfigureAwait(false);
				lateBefore = await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false);

				if (anotherTransactionHoldsTheKey)
				{
					RawSession latecomer = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
					await using (latecomer.ConfigureAwait(false))
					{
						await HoldInstanceAsync(latecomer, lateKey, cancellationToken).ConfigureAwait(false);

						// The larger key is let go: the call takes it, sends, finds the key that appeared held, and starts over, and
						// by then it waits for that key in the order it takes keys in, which is the first it takes.
						await holder.CommitAsync(cancellationToken).ConfigureAwait(false);
						int? waiting = await WaitUntilBlockedAsync(send, SEND_PROCEDURE, latecomer.ProcessId, cancellationToken).ConfigureAwait(false);
						if (waiting is not null)
						{
							whileBlocked = new BlockedObservation(
								await CountMessagesWithPayloadAsync(EVENT_PAYLOAD, cancellationToken).ConfigureAwait(false),
								await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false),
								await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false),
								await IsInstanceFreeAsync(heldKey, cancellationToken).ConfigureAwait(false),
								OwnRowFree: null);
						}

						abort = await ReleaseAndAwaitAsync(latecomer, send, cancellationToken).ConfigureAwait(false);
					}
				}
				else
				{
					abort = await ReleaseAndAwaitAsync(holder, send, cancellationToken).ConfigureAwait(false);
				}
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(false);
		}

		return new LateKeyOutcome(
			abort,
			whileBlocked,
			heldBefore,
			await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false),
			lateBefore,
			await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false),
			await CountMessagesWithPayloadAsync(EVENT_PAYLOAD, cancellationToken).ConfigureAwait(false),
			eventAt);
	}

	/// <summary>Turns the missing observation of a call that never waited for the late key's holder into the failure that says so.</summary>
	/// <exception cref="Xunit.Sdk.XunitException">The call ended without ever waiting for the holder of the key that appeared.</exception>
	private static BlockedObservation RequireBlocked(LateKeyOutcome outcome)
	{
		if (outcome.WhileBlocked is not null)
		{
			return outcome.WhileBlocked;
		}

		string ended = outcome.Abort is null
			? "completed, so the key that appeared was either taken in the wrong order or never told of the message"
			: $"ended with {outcome.Abort.GetType().Name}: {outcome.Abort.Message}";
		throw new Xunit.Sdk.XunitException($"The call never waited for the transaction that holds the key that appeared; it {ended}.");
	}

	/// <summary>Lets the call that waits for the held row go on, by ending the holder's transaction, and waits for the call to end.</summary>
	/// <returns>The transient exception the call ended with, or <see langword="null"/> when it succeeded.</returns>
	private static async Task<Exception?> ReleaseAndAwaitAsync(RawSession holder, Task send, CancellationToken cancellationToken)
	{
		await holder.CommitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			await send.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), cancellationToken).ConfigureAwait(false);
			return null;
		}
		catch (TransientWorkflowStoreException ex)
		{
			return ex;
		}
	}

	/// <summary>
	/// Checkpoints a claimed instance that messages a key that does not exist yet and an existing key that a raw session holds,
	/// the first sorting before the claimed instance and the claimed instance before the second: the call passes the first, takes
	/// its own row and waits at the second. The first key is created meanwhile and taken by another session; the holder of the
	/// second key lets go, so that the call finds the key it passed taken, discards its first attempt and starts over, and the
	/// scenario looks at the rows while the call waits for that key. The call takes that key before its own row, in the order.
	/// </summary>
	private async Task<LateKeyOutcome> CheckpointWhileAKeyAppearsAsync(CancellationToken cancellationToken)
	{
		string lateKey = $"alpha-{Guid.NewGuid():N}";
		string ownId = $"mike-{Guid.NewGuid():N}";
		string heldKey = $"zulu-{Guid.NewGuid():N}";
		await AssertAscendingAsync([lateKey, ownId, heldKey], cancellationToken).ConfigureAwait(false);

		WorkflowClaim claim = await CreateAndClaimAsync(ownId, WorkflowWorkItemKind.Workflow, cancellationToken).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(NewCreateRequest(heldKey), cancellationToken).ConfigureAwait(false);
		Visibility heldBefore = await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false);
		DateTime eventAt = PastInstant();

		Visibility lateBefore;
		Exception? abort = null;
		BlockedObservation? whileBlocked = null;
		Task? call = null;
		try
		{
			RawSession holder = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
			await using (holder.ConfigureAwait(false))
			{
				await HoldInstanceAsync(holder, heldKey, cancellationToken).ConfigureAwait(false);

				Task checkpoint = Store.CheckpointWorkflowAsync(
					BuildCheckpoint(claim, workflowMessages: [EventMessage(lateKey, eventAt), EventMessage(heldKey, eventAt)], stepMessages: [], customStatus: null),
					cancellationToken);
				call = checkpoint;
				int? backend = await WaitUntilBlockedAsync(checkpoint, CHECKPOINT_PROCEDURE, holder.ProcessId, cancellationToken).ConfigureAwait(false);
				Assert.True(backend is not null, "The checkpoint finished without waiting for the row a raw session holds: it never reached its ordered locks.");

				await Store.CreateWorkflowAsync(NewCreateRequest(lateKey), cancellationToken).ConfigureAwait(false);
				lateBefore = await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false);

				RawSession latecomer = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
				await using (latecomer.ConfigureAwait(false))
				{
					await HoldInstanceAsync(latecomer, lateKey, cancellationToken).ConfigureAwait(false);

					await holder.CommitAsync(cancellationToken).ConfigureAwait(false);
					int? waiting = await WaitUntilBlockedAsync(checkpoint, CHECKPOINT_PROCEDURE, latecomer.ProcessId, cancellationToken).ConfigureAwait(false);
					if (waiting is not null)
					{
						whileBlocked = new BlockedObservation(
							await CountMessagesWithPayloadAsync(EVENT_PAYLOAD, cancellationToken).ConfigureAwait(false),
							await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false),
							await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false),
							await IsInstanceFreeAsync(heldKey, cancellationToken).ConfigureAwait(false),
							await IsInstanceFreeAsync(ownId, cancellationToken).ConfigureAwait(false));
					}

					abort = await ReleaseAndAwaitAsync(latecomer, checkpoint, cancellationToken).ConfigureAwait(false);
				}
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(false);
		}

		return new LateKeyOutcome(
			abort,
			whileBlocked,
			heldBefore,
			await ReadVisibilityAsync(heldKey, cancellationToken).ConfigureAwait(false),
			lateBefore,
			await ReadVisibilityAsync(lateKey, cancellationToken).ConfigureAwait(false),
			await CountMessagesWithPayloadAsync(EVENT_PAYLOAD, cancellationToken).ConfigureAwait(false),
			eventAt);
	}

	/// <summary>
	/// Checkpoints a claimed instance that messages one existing instance, while a raw session holds that instance, and reports
	/// whether the claimed instance's own row is free by the time the call waits.
	/// </summary>
	private async Task<bool> CheckpointWhileATargetIsHeldAsync(string ownId, string targetId, CancellationToken cancellationToken)
	{
		WorkflowClaim claim = await CreateAndClaimAsync(ownId, WorkflowWorkItemKind.Workflow, cancellationToken).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(NewCreateRequest(targetId), cancellationToken).ConfigureAwait(false);

		bool ownRowFree;
		Task? call = null;
		try
		{
			RawSession holder = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
			await using (holder.ConfigureAwait(false))
			{
				await HoldInstanceAsync(holder, targetId, cancellationToken).ConfigureAwait(false);

				Task checkpoint = Store.CheckpointWorkflowAsync(
					BuildCheckpoint(claim, workflowMessages: [EventMessage(targetId, PastInstant())], stepMessages: [], customStatus: null),
					cancellationToken);
				call = checkpoint;
				int? backend = await WaitUntilBlockedAsync(checkpoint, CHECKPOINT_PROCEDURE, holder.ProcessId, cancellationToken).ConfigureAwait(false);
				Assert.True(backend is not null, "The checkpoint finished without waiting for the row a raw session holds.");

				ownRowFree = await IsInstanceFreeAsync(ownId, cancellationToken).ConfigureAwait(false);

				await holder.CommitAsync(cancellationToken).ConfigureAwait(false);
				await checkpoint.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			await ObserveAsync(call).ConfigureAwait(false);
		}

		return ownRowFree;
	}

	/// <summary>Makes an entity that cleanup may delete: created, claimed as an entity, and checkpointed with an empty custom status and nothing in its inbox.</summary>
	private async Task SeedEmptyEntityAsync(string entityId, CancellationToken cancellationToken)
	{
		WorkflowClaim claim = await CreateAndClaimAsync(entityId, WorkflowWorkItemKind.Entity, cancellationToken).ConfigureAwait(false);
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(claim, workflowMessages: [], stepMessages: [], customStatus: "{}"), cancellationToken).ConfigureAwait(false);
	}

	private async Task<WorkflowClaim> CreateAndClaimAsync(string instanceId, WorkflowWorkItemKind kind, CancellationToken cancellationToken)
	{
		await Store.CreateWorkflowAsync(NewCreateRequest(instanceId), cancellationToken).ConfigureAwait(false);
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(kind, TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), cancellationToken).ConfigureAwait(false);
		if (claim is null || !string.Equals(claim.InstanceId, instanceId, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"Setup meant to claim '{instanceId}' and got '{claim?.InstanceId ?? "nothing"}': the hub held an instance it should not.");
		}

		return claim;
	}

	/// <summary>
	/// A raw session that behaves like a checkpoint holds an instance's row with <c>FOR NO KEY UPDATE</c>, and the hub is deleted
	/// through the store while it does. The deletion is observed while it waits, then the session does the write a checkpoint makes
	/// after its pass, an upsert of the instance's execution row, and commits. Both calls are given a bounded time, so that a cycle
	/// ends in the server's deadlock error within seconds and is recorded, not waited for.
	/// </summary>
	private async Task<HubDeleteOutcome> DeleteHubWhileACheckpointHoldsAnInstanceAsync(CancellationToken cancellationToken)
	{
		string instanceId = $"hubdelete-{Guid.NewGuid():N}";
		await Store.CreateWorkflowAsync(NewCreateRequest(instanceId), cancellationToken).ConfigureAwait(false);

		bool executionRowFree;
		Exception? upsertAbort = null;
		Exception? deleteAbort = null;
		Task? deletion = null;
		try
		{
			RawSession checkpoint = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
			await using (checkpoint.ConfigureAwait(false))
			{
				await HoldInstanceWithoutKeyChangeAsync(checkpoint, instanceId, cancellationToken).ConfigureAwait(false);

				Task deleteCall = _store!.DeleteAsync(cancellationToken);
				deletion = deleteCall;
				int? backend = await WaitUntilBlockedAsync(deleteCall, DELETE_HUB_PROCEDURE, checkpoint.ProcessId, cancellationToken).ConfigureAwait(false);
				Assert.True(backend is not null, "The hub deletion finished without waiting for the instance row a raw session holds.");

				// A deletion that took the instance rows first has touched nothing else yet; one that emptied the tables first holds the
				// execution rows it has deleted and not committed.
				executionRowFree = await IsFreeAsync(
					"SELECT 1 FROM WORKFLOW.EXECUTIONS WHERE HUB = @hub AND INSTANCE_ID = @id FOR UPDATE NOWAIT",
					parameters =>
					{
						_ = parameters.AddWithValue("hub", _hub);
						_ = parameters.AddWithValue("id", instanceId);
					},
					cancellationToken).ConfigureAwait(false);

				try
				{
					await UpsertExecutionAsync(checkpoint, instanceId, cancellationToken).WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), cancellationToken).ConfigureAwait(false);
					await checkpoint.CommitAsync(cancellationToken).ConfigureAwait(false);
				}
				catch (PostgresException ex)
				{
					upsertAbort = ex;
					await checkpoint.RollbackAsync(cancellationToken).ConfigureAwait(false);
				}

				try
				{
					await deleteCall.WaitAsync(TimeSpan.FromSeconds(WAIT_SECONDS), cancellationToken).ConfigureAwait(false);
				}
				catch (WorkflowStoreException ex)
				{
					deleteAbort = ex;
				}
			}
		}
		finally
		{
			await ObserveAsync(deletion).ConfigureAwait(false);
		}

		long rowsLeft =
			await CountForHubAsync("SELECT COUNT(*) FROM WORKFLOW.INSTANCES WHERE HUB = @hub", cancellationToken).ConfigureAwait(false)
			+ await CountForHubAsync("SELECT COUNT(*) FROM WORKFLOW.EXECUTIONS WHERE HUB = @hub", cancellationToken).ConfigureAwait(false)
			+ await CountForHubAsync("SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @hub", cancellationToken).ConfigureAwait(false)
			+ await CountForHubAsync("SELECT COUNT(*) FROM WORKFLOW.HUBS WHERE NAME = @hub", cancellationToken).ConfigureAwait(false);
		return new HubDeleteOutcome(executionRowFree, upsertAbort, deleteAbort, rowsLeft);
	}

	#endregion
}
