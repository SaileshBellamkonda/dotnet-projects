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
	/// <summary>Applies one operation, folding its result into the running state.</summary>
	/// <remarks>
	/// A failing operation is not a failing batch. It leaves the state exactly as it found it and the fold
	/// continues with the next message — the same isolation a step gets from its own retry boundary, and the
	/// reason an entity author may throw instead of unwinding by hand. Aborting the batch instead would make one
	/// bad operation block every well-formed one queued behind it, permanently.
	/// </remarks>
	private async Task<string?> ApplyAsync(
		EntityDefinition definition,
		WorkflowWorkItem workItem,
		string entityName,
		string entityKey,
		string operationName,
		string? input,
		EntityCallScheduledRecord? call,
		string? state,
		List<WorkflowMessage> effects,
		List<WorkflowMessage> replies,
		Activity? activity)
	{
		// Effects are staged per operation and only merged once it succeeds: an operation that rolled its state
		// back must not leave behind the signals it sent on the way to failing. A REPLY is not staged this way —
		// see the failure paths below.
		List<WorkflowMessage> staged = [];
		BatchEntityOperationContext context = new(
			new WorkflowInstanceId { InstanceId = workItem.InstanceId, ExecutionId = workItem.ExecutionId },
			entityName,
			entityKey,
			operationName,
			input,
			state,
			PayloadSerializer,
			staged);

		EntityOperationResult result;
		try
		{
			result = await definition.RunOperation(context).ConfigureAwait(false);
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			// EntityBase<TState> converts a throw into a reported failure, so reaching here means a definition
			// that does not — a hand-rolled one, or a failure raised outside the operation body itself.
			EngineLog.EntityOperationThrew(Logger, workItem.InstanceId, operationName, exception);
			Metrics.RecordEntityOperation(entityName, EngineMetrics.ENTITY_OPERATION_THREW);
			activity?.AddException(exception);
			FailureDetails operationFailure = FailureDetails.FromException(exception);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, operationFailure.Category.ToString());
			AddFailureReply(replies, call, exception.Message, operationFailure);
			return state;
		}

		if (result.FailureDetails is { } failure)
		{
			EngineLog.EntityOperationFailed(
				Logger,
				workItem.InstanceId,
				operationName,
				new InvalidOperationException($"{failure.ErrorType}: {failure.ErrorMessage}"));
			Metrics.RecordEntityOperation(entityName, EngineMetrics.ENTITY_OPERATION_FAILED);
			AddFailureReply(replies, call, failure.ErrorMessage ?? "The entity operation failed.", failure);
			return state;
		}

		Metrics.RecordEntityOperation(entityName, EngineMetrics.ENTITY_OPERATION_COMPLETED);
		effects.AddRange(staged);

		if (call is not null)
		{
			replies.Add(ReplyTo(call, new EntityCallCompletedRecord { EventId = -1, TaskScheduledId = call.EventId, Result = result.Result }));
		}

		return result.State;
	}

	/// <summary>Takes the critical section for a request, or defers it until the current holder leaves.</summary>
	/// <returns>The lock this entity holds after the request — the new one if it was taken, otherwise the existing one.</returns>
	/// <remarks>
	/// <strong>Re-entrant for the same holder</strong>, so a request that is redelivered — after a lease lapsed
	/// mid-chain, say — is idempotent rather than a self-deadlock.
	/// <para>
	/// The chain is what acquires the whole set: each entity locks itself and forwards to the next id in
	/// <see cref="EntityLockRequestedRecord.LockSet"/>, and the <em>last</em> one grants, because only it knows
	/// every member is held. The set is sorted by the caller and forwarded in that order, which is the entire
	/// deadlock-freedom argument: two callers with overlapping sets acquire in the same order, so neither can be
	/// holding what the other needs next.
	/// </para>
	/// </remarks>
	private EntityLockRequestedRecord? AcquireOrDefer(
		WorkflowWorkItem workItem,
		EntityLockRequestedRecord? heldLock,
		EntityLockRequestedRecord request,
		List<WorkflowMessage> outbound)
	{
		if (heldLock is not null && !string.Equals(heldLock.ReplyToInstanceId, request.ReplyToInstanceId, StringComparison.Ordinal))
		{
			Defer(outbound, workItem, DeferredCopy(request));
			return heldLock;
		}

		string? next = NextInChain(request.LockSet, workItem.InstanceId);
		if (next is null)
		{
			outbound.Add(new WorkflowMessage
			{
				Event = new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = request.TaskScheduledId },
				Instance = new WorkflowInstanceId
				{
					InstanceId = request.ReplyToInstanceId,
					ExecutionId = request.ReplyToExecutionId ?? string.Empty,
				},
			});
		}
		else
		{
			outbound.Add(new WorkflowMessage
			{
				Event = ForwardedCopy(request, SetToForward(heldLock, request, workItem.InstanceId)),
				Instance = new WorkflowInstanceId { InstanceId = next },
			});
		}

		// Stored WITHOUT a delivery time: this record is about to become the entity's own durable record of the
		// section it is inside, and a leftover deferral instant there would be meaningless.
		return ForwardedCopy(request, request.LockSet);
	}

	/// <summary>Chooses the set a request travels on with: without this entity, if it already holds it for an earlier request of the same execution.</summary>
	/// <remarks>
	/// What is ahead of a later entity in the set is then only what the request itself took, which is what a rejection
	/// there releases. A lock held since another execution of the caller has nobody left to leave it, so it stays in.
	/// </remarks>
	private static IReadOnlyList<string> SetToForward(EntityLockRequestedRecord? heldLock, EntityLockRequestedRecord request, string instanceId)
		=> heldLock is not null
			&& heldLock.TaskScheduledId != request.TaskScheduledId
			&& string.Equals(heldLock.ReplyToExecutionId, request.ReplyToExecutionId, StringComparison.Ordinal)
				? [.. request.LockSet.Where(id => !string.Equals(id, instanceId, StringComparison.Ordinal))]
				: request.LockSet;

	/// <summary>Releases what a lock request had taken before this entity rejected it: every entity ahead of this one in the set it arrived with.</summary>
	/// <remarks>
	/// Each of them took the section before sending the request on, and the caller is only told that the request failed,
	/// so it gets no scope to dispose. As with any release, an entity held by somebody else ignores it.
	/// </remarks>
	private static void ReleaseTakenAhead(List<WorkflowMessage> outbound, string instanceId, EntityLockRequestedRecord request)
	{
		foreach (string ahead in request.LockSet.TakeWhile(id => !string.Equals(id, instanceId, StringComparison.Ordinal)))
		{
			outbound.Add(new WorkflowMessage
			{
				Event = new EntityLockReleasedRecord { EventId = -1, LockedBy = request.ReplyToInstanceId },
				Instance = new WorkflowInstanceId { InstanceId = ahead },
			});
		}
	}

	/// <summary>Reads the critical section a claimed entity is inside, or <see langword="null"/> if it is unlocked.</summary>
	/// <remarks>Carried in the entity's own history because there is nowhere else: the execution's input is the user's state verbatim, and custom status is written but never read back.</remarks>
	private static EntityLockRequestedRecord? HeldLockOf(WorkflowWorkItem workItem)
		=> workItem.ReplayState.Events.OfType<EntityLockRequestedRecord>().LastOrDefault();

	/// <summary>Ends the critical section if the release names its holder.</summary>
	/// <returns>The lock this entity holds after the release.</returns>
	/// <remarks>A release from anyone but the current holder is ignored rather than obeyed: a stale one, from a caller whose lock already lapsed and was reclaimed, must not free a section its successor is relying on.</remarks>
	private static EntityLockRequestedRecord? Release(EntityLockRequestedRecord? heldLock, string lockedBy)
		=> heldLock is not null && string.Equals(heldLock.ReplyToInstanceId, lockedBy, StringComparison.Ordinal) ? null : heldLock;

	/// <summary>Applies an operator's release, and records whether it ended anything.</summary>
	/// <returns>The lock this entity holds after the release.</returns>
	/// <remarks>Same identity check as an ordinary release — "force" describes where this message came from (an operator, outside the acquiring workflow's own call stack), not a bypass of the one check that stops a stale release from stealing a section its legitimate successor now holds.</remarks>
	private EntityLockRequestedRecord? ForceRelease(WorkflowWorkItem workItem, EntityLockRequestedRecord? heldLock, EntityLockForceReleasedRecord forceRelease)
	{
		EntityLockRequestedRecord? remaining = Release(heldLock, forceRelease.LockedBy);

		// Logged unconditionally: an operator whose force-release landed as a no-op (the real holder had already
		// changed) needs that visible somewhere, and this is the one place it can be recorded.
		EngineLog.EntityLockForceReleased(Logger, _name, workItem.InstanceId, forceRelease.LockedBy, heldLock is not null && remaining is null, forceRelease.Reason);
		return remaining;
	}

	/// <summary>Finds the entity that must be locked after this one, or <see langword="null"/> if this is the last.</summary>
	/// <remarks>Treats an instance absent from the set as the last link rather than throwing: the alternative is a request that can never be answered, which strands its caller.</remarks>
	private static string? NextInChain(IReadOnlyList<string> lockSet, string instanceId)
	{
		for (int index = 0; index < lockSet.Count - 1; index++)
		{
			if (string.Equals(lockSet[index], instanceId, StringComparison.Ordinal))
			{
				return lockSet[index + 1];
			}
		}

		return null;
	}

	/// <summary>Copies a signal, stamped to come back after the deferral interval.</summary>
	/// <remarks>Hand-listed rather than a <c>with</c> expression: these history records are sealed classes, not records, so a property added to one and not added here is dropped silently with no compiler warning.</remarks>
	private EventRaisedRecord DeferredCopy(EventRaisedRecord signal) => new()
	{
		EventId = signal.EventId,
		Name = signal.Name,
		Input = signal.Input,
		DeliverAt = DeferUntil(),
		TraceParent = signal.TraceParent,
		TraceState = signal.TraceState,
	};

	/// <summary>Copies a call, stamped to come back after the deferral interval.</summary>
	/// <remarks>See <see cref="DeferredCopy(EventRaisedRecord)"/> for why this is hand-listed.</remarks>
	private EntityCallScheduledRecord DeferredCopy(EntityCallScheduledRecord call) => new()
	{
		EventId = call.EventId,
		InstanceId = call.InstanceId,
		Name = call.Name,
		Input = call.Input,
		ReplyToInstanceId = call.ReplyToInstanceId,
		ReplyToExecutionId = call.ReplyToExecutionId,
		DeliverAt = DeferUntil(),
		TraceParent = call.TraceParent,
		TraceState = call.TraceState,
	};

	/// <summary>Copies a lock request, stamped to come back after the deferral interval.</summary>
	/// <remarks>See <see cref="DeferredCopy(EventRaisedRecord)"/> for why this is hand-listed.</remarks>
	private EntityLockRequestedRecord DeferredCopy(EntityLockRequestedRecord request) => new()
	{
		EventId = request.EventId,
		LockSet = request.LockSet,
		ReplyToInstanceId = request.ReplyToInstanceId,
		ReplyToExecutionId = request.ReplyToExecutionId,
		TaskScheduledId = request.TaskScheduledId,
		DeliverAt = DeferUntil(),
		TraceParent = request.TraceParent,
		TraceState = request.TraceState,
	};

	/// <summary>Copies a lock request for the next link in the chain, and for this entity's own record of the section.</summary>
	/// <remarks>
	/// The deferral instant is dropped: it described when <em>this</em> entity should look again, and means
	/// nothing to the next entity or to the durable record of a section already entered. See
	/// <see cref="DeferredCopy(EventRaisedRecord)"/> for why this is hand-listed.
	/// </remarks>
	private static EntityLockRequestedRecord ForwardedCopy(EntityLockRequestedRecord request, IReadOnlyList<string> lockSet) => new()
	{
		EventId = -1,
		LockSet = lockSet,
		ReplyToInstanceId = request.ReplyToInstanceId,
		ReplyToExecutionId = request.ReplyToExecutionId,
		TaskScheduledId = request.TaskScheduledId,
		TraceParent = request.TraceParent,
		TraceState = request.TraceState,
	};

	/// <summary>Re-sends a message this entity cannot act on yet back to itself.</summary>
	/// <remarks>
	/// The inbox is the waiting room. Deferring this way needs no durable waiter list and cannot lose the
	/// message: it is consumed and re-enqueued inside the one checkpoint transaction, so a crash between the two
	/// is not a state either can be observed in.
	/// </remarks>
	private static void Defer(List<WorkflowMessage> outbound, WorkflowWorkItem workItem, WorkflowEvent deferred)
		=> outbound.Add(new WorkflowMessage
		{
			Event = deferred,
			Instance = new WorkflowInstanceId { InstanceId = workItem.InstanceId },
		});

	/// <summary>Computes when a deferred message should come back.</summary>
	private DateTime DeferUntil() => TimeProvider.GetUtcNow().UtcDateTime + DeferredMessageRetryInterval;

	/// <summary>Queues the failure answer a caller is owed, if this operation was a call at all.</summary>
	/// <remarks>
	/// A no-op for a signal, which nobody is waiting on. For a call it is the difference between a workflow that
	/// catches an exception and one that stays <c>Running</c> forever: the caller is parked on an awaiter only a
	/// reply can resolve, and this batch's messages are consumed whether or not one is sent.
	/// </remarks>
	private static void AddFailureReply(List<WorkflowMessage> replies, EntityCallScheduledRecord? call, string reason, FailureDetails? failureDetails)
	{
		if (call is null)
		{
			return;
		}

		replies.Add(ReplyTo(call, new EntityCallFailedRecord
		{
			EventId = -1,
			TaskScheduledId = call.EventId,
			Reason = reason,
			FailureDetails = failureDetails,
		}));
	}

	/// <summary>Addresses a reply back to the execution that made the call.</summary>
	/// <remarks>
	/// <strong>The execution, not merely the instance.</strong> Task ids restart at zero in each new execution,
	/// so a reply that arrives after the caller continued as new would otherwise resolve whatever the next
	/// generation scheduled under the same id. Naming the execution lets the workflow dispatcher's stale-message
	/// rule drop it instead.
	/// </remarks>
	private static WorkflowMessage ReplyTo(EntityCallScheduledRecord call, WorkflowEvent reply) => new()
	{
		Event = reply,
		Instance = new WorkflowInstanceId
		{
			InstanceId = call.ReplyToInstanceId ?? string.Empty,
			ExecutionId = call.ReplyToExecutionId ?? string.Empty,
		},
	};
}
