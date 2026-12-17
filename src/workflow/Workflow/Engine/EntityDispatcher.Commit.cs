// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class EntityDispatcher
{
	/// <summary>Consumes a batch that cannot be applied, answering any calls in it and applying its lock releases; the entity is otherwise left as it was.</summary>
	/// <remarks>
	/// Consuming rather than abandoning is the whole point: an abandoned batch comes straight back, and comes
	/// back <em>first</em>. The signals are dropped, so the failure is bounded to the messages that caused it
	/// rather than becoming a permanent claim/abandon loop against a shared pool. The log line is the durable
	/// evidence for those; there is nowhere else to record one, since an entity with no registration has no
	/// definition to write a status on its behalf.
	/// <para>
	/// <strong>Calls are not dropped — they are failed.</strong> A caller parked on a reply needs an answer
	/// regardless of why this worker could not produce one.
	/// </para>
	/// <para>
	/// <strong>A lock request is failed too, and what it had already taken is released</strong> in the same checkpoint,
	/// by sending the entities ahead of this one the caller's release. Nothing is added to the caller's history, so
	/// an execution already under way replays as before.
	/// </para>
	/// <para>
	/// <strong>Lock releases are not dropped — they are applied.</strong> Nothing sends a release a second time, so
	/// one consumed without effect would leave the entity locked for good, deferring every other caller once it can
	/// run again. Releasing needs nothing from the definition: the holder is in the claimed history, and the state is
	/// carried over as the opaque string it is. A batch that ends the section therefore commits as any other does, as
	/// a new execution with the same state and no lock.
	/// </para>
	/// <para>
	/// Any other parked batch publishes no state, because the checkpoint is handed an empty replay state. A state built
	/// from the claimed history would carry no custom status, and writing it would erase what says that the entity
	/// exists and who holds its lock, leaving an entity that has state open to empty-entity cleanup.
	/// </para>
	/// </remarks>
	private async Task ParkAsync(WorkflowWorkItem workItem, string? entityName, string reason)
	{
		// Every CALL in the parked batch is still answered. The caller is parked on an awaiter nothing else can
		// resolve, and parking consumes the batch's messages either way — so staying silent here would not fail
		// the call, it would leave the calling workflow Running for the rest of the deployment's life.
		List<WorkflowMessage> replies = [];
		EntityLockRequestedRecord? heldBefore = HeldLockOf(workItem);
		EntityLockRequestedRecord? heldLock = heldBefore;
		foreach (WorkflowMessage message in workItem.NewMessages)
		{
			FailureDetails details = new("System.InvalidOperationException", reason);
			switch (message.Event)
			{
				case EntityCallScheduledRecord call:
					AddFailureReply(replies, call, reason, details);
					break;

				// A lock request parks its caller exactly as a call does, so it is owed an answer for exactly the
				// same reason. The failure travels as a call failure because that is the shape the caller's
				// awaiter already resolves against — a dedicated "lock denied" record would add a wire type whose
				// only job is to reach the same handler.
				case EntityLockRequestedRecord request:
					ReleaseTakenAhead(replies, workItem.InstanceId, request);
					replies.Add(new WorkflowMessage
					{
						Event = new EntityCallFailedRecord
						{
							EventId = -1,
							TaskScheduledId = request.TaskScheduledId,
							Reason = reason,
							FailureDetails = details,
						},
						Instance = new WorkflowInstanceId
						{
							InstanceId = request.ReplyToInstanceId,
							ExecutionId = request.ReplyToExecutionId ?? string.Empty,
						},
					});
					break;

				case EntityLockReleasedRecord release:
					heldLock = Release(heldLock, release.LockedBy);
					break;

				case EntityLockForceReleasedRecord forceRelease:
					heldLock = ForceRelease(workItem, heldLock, forceRelease);
					break;

				default:
					break;
			}
		}

		// A lock is only ever taken by a batch whose entity name parsed, so one parked without a name holds none.
		if (entityName is not null && heldBefore is not null && heldLock is null)
		{
			await CommitAsync(workItem, entityName, workItem.ReplayState.ExecutionStartedEvent?.Input, replies, heldLock: null).ConfigureAwait(false);
			return;
		}

		await _checkpoint(new WorkflowCheckpointRequest
		{
			WorkItem = workItem,

			// Not the claimed history: see the remarks.
			ReplayState = new WorkflowReplayState(),
			StepMessages = [],
			TimerMessages = [],
			WorkflowMessages = replies,
			NewExecution = null,
		}).ConfigureAwait(false);
	}

	/// <summary>Commits the batch as a new execution carrying the entity's state forward.</summary>
	/// <remarks>
	/// The rotation is not an optimization — it is how an entity's state persists at all. An execution's input is
	/// immutable once it is set (the checkpoint upsert fills <c>INPUT</c> only while it is still <c>NULL</c> and
	/// never overwrites it, because what an execution started with cannot change), so the only way to write a new
	/// state is to start a new execution with it.
	/// </remarks>
	private async Task CommitAsync(WorkflowWorkItem workItem, string entityName, string? state, List<WorkflowMessage> effects, EntityLockRequestedRecord? heldLock)
	{
		string newExecutionId = Guid.NewGuid().ToString("N");
		WorkflowReplayState seedState = new();
		seedState.AddEvent(new ExecutionStartedRecord
		{
			EventId = -1,
			Input = state,
			Name = entityName,
			Version = workItem.ReplayState.ExecutionStartedEvent?.Version ?? string.Empty,
			Instance = new WorkflowInstanceId { InstanceId = workItem.InstanceId, ExecutionId = newExecutionId },
		});

		// The lock rides into the next generation's seed, which is what makes it survive the rotation every
		// batch performs. Omitted when the section was released, so "unlocked" is the absence of the record
		// rather than a record saying so — the same rule the status tokens follow.
		if (heldLock is not null)
		{
			seedState.AddEvent(heldLock);
		}

		await _checkpoint(new WorkflowCheckpointRequest
		{
			WorkItem = workItem,
			ReplayState = workItem.ReplayState,
			StepMessages = [],
			TimerMessages = [],
			WorkflowMessages = effects,
			NewExecution = new WorkflowNewExecution
			{
				NewExecutionId = newExecutionId,
				SeedState = seedState,
				Reason = WorkflowNewExecutionReason.ContinueAsNew,
			},

			// Backlog is not tracked here: with the claim bounded, whatever is still queued lives in the store's
			// own inbox rather than in anything this dispatcher holds, and reporting a number it would have to
			// guess at is worse than reporting none.
			//
			// The lock holder IS published, and is the half of this contract the store already reads: the
			// orphaned-lock predicate in FN_LIST_ENTITIES_FOR_CLEANUP is how an operator finds sections whose
			// holder died without releasing.
			CustomStatus = BuildCustomStatus(state, heldLock?.ReplyToInstanceId, backlog: 0),
		}).ConfigureAwait(false);
	}
}
