// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcher
{
	/// <summary>Finds an approval these actions would open: none when they also end the execution, which opens nothing.</summary>
	private static RequestApprovalAction? FindApprovalToOpen(IReadOnlyList<WorkflowAction> actions)
		=> actions.Any(static action => action is CompleteWorkflowAction) ? null : actions.OfType<RequestApprovalAction>().FirstOrDefault();

	/// <summary>Builds the failure that replaces a turn asking for an approval nothing can keep.</summary>
	private static CompleteWorkflowAction FailForUnsupportedApproval(string workflowName, RequestApprovalAction request)
		=> new()
		{
			Id = request.Id,
			Status = WorkflowStatus.Failed,
			FailureDetails = new FailureDetails(
				errorType: typeof(NotSupportedException).FullName!,
				errorMessage: $"Workflow '{workflowName}' asked group '{request.GroupName}' for an approval, but its workflow store keeps none: it does not implement {nameof(IWorkflowApprovalStore)}.",
				isNonRetriable: true),
		};

	/// <summary>Records an approval request in history and adds the approval to what this checkpoint opens.</summary>
	/// <remarks>The expiry counts from this turn's marker, not from the turn replay was passing through when the body asked.</remarks>
	private static void TranslateRequestApproval(WorkflowReplayState state, RequestApprovalAction action, ApprovalChanges approvals)
	{
		DateTime requestedAt = TurnTime(state);
		ApprovalRequestedRecord requested = new()
		{
			EventId = action.Id,
			ApprovalId = Guid.NewGuid().ToString("N"),
			GroupName = action.GroupName,
			Description = action.Description,
			Timeout = action.Timeout,
			ExpiresAt = ExpiryOf(requestedAt, action.Timeout),
		};

		state.AddEvent(requested);
		approvals.Opened.Add(DescribeApproval(state.Instance!, requested, requestedAt));
	}

	/// <summary>Copies an approval a rewind asks again for the execution it mints: a new id, so decisions on the old one answer nothing, and a new expiry.</summary>
	private static ApprovalRequestedRecord ReissueApproval(ApprovalRequestedRecord requested, DateTime rewoundAt)
		=> new()
		{
			EventId = requested.EventId,
			ApprovalId = Guid.NewGuid().ToString("N"),
			GroupName = requested.GroupName,
			Description = requested.Description,
			Timeout = requested.Timeout,
			ExpiresAt = ExpiryOf(rewoundAt, requested.Timeout),
		};

	/// <summary>Records an approval's withdrawal in history and adds the approval to what this checkpoint closes.</summary>
	private static void TranslateCancelApproval(WorkflowReplayState state, CancelApprovalAction action, ApprovalChanges approvals)
	{
		state.AddEvent(new ApprovalCanceledRecord { EventId = action.Id, TaskScheduledId = action.ApprovalTaskId, ApprovalId = action.ApprovalId });
		approvals.Closed.Add(action.ApprovalId);
	}

	/// <summary>Closes every approval an execution that is ending still has open.</summary>
	private static void CloseApprovals(WorkflowReplayState endedState, ApprovalChanges approvals)
	{
		foreach (ApprovalRequestedRecord unanswered in FindUnansweredApprovals(endedState))
		{
			// One this very batch asked for is simply never opened, so there is nothing to close.
			if (approvals.Opened.RemoveAll(opened => string.Equals(opened.ApprovalId, unanswered.ApprovalId, StringComparison.Ordinal)) == 0)
			{
				approvals.Closed.Add(unanswered.ApprovalId);
			}
		}
	}

	/// <summary>Finds the timed-out approvals a rewind can ask again: those with no work it keeps recorded after the timeout.</summary>
	/// <remarks>
	/// Only a timeout is asked again: an approval granted or denied is a successful result. Work recorded after a timeout
	/// arrived may have been recorded by a body acting on it. A rewind that keeps such work has to keep the timeout too:
	/// asking again would leave the work with nothing to produce it, and replay would reject the new execution. So the
	/// timeout stands both where the workflow carried on successfully past it and where it only did something about it
	/// before failing. A task the rewind strips does not count.
	/// </remarks>
	private static HashSet<string> FindTimeoutsToAskAgain(IReadOnlyList<WorkflowEvent> history, HashSet<int> strippedTaskIds)
	{
		HashSet<string> settled = new(StringComparer.Ordinal);
		HashSet<string> timedOut = new(StringComparer.Ordinal);
		foreach (WorkflowEvent evt in history)
		{
			switch (evt)
			{
				// Only the first answer to a request is applied, and a withdrawn request takes none.
				case ApprovalResolvedRecord resolved:
					if (settled.Add(resolved.ApprovalId) && resolved.Decision == ApprovalDecision.TimeOut)
					{
						timedOut.Add(resolved.ApprovalId);
					}

					break;

				case ApprovalCanceledRecord canceled:
					settled.Add(canceled.ApprovalId);
					timedOut.Clear();
					break;

				case StepScheduledRecord scheduled when strippedTaskIds.Contains(scheduled.EventId):
					break;

				// Every record a replay has to produce again.
				case StepScheduledRecord or TimerCreatedRecord or SubWorkflowCreatedRecord or EventSentRecord
					or EntityCallScheduledRecord or EntityLockRequestedRecord or EntityLockReleasedRecord
					or ApprovalRequestedRecord or VersionRecordedRecord:
					timedOut.Clear();
					break;
			}
		}

		return timedOut;
	}

	/// <summary>Finds the approvals a history asked for and records neither a decision nor a withdrawal of.</summary>
	private static List<ApprovalRequestedRecord> FindUnansweredApprovals(WorkflowReplayState state)
	{
		HashSet<string> answered = new(StringComparer.Ordinal);
		foreach (WorkflowEvent workflowEvent in state.Events)
		{
			switch (workflowEvent)
			{
				case ApprovalResolvedRecord resolved:
					answered.Add(resolved.ApprovalId);
					break;

				case ApprovalCanceledRecord canceled:
					answered.Add(canceled.ApprovalId);
					break;
			}
		}

		return [.. state.Events.OfType<ApprovalRequestedRecord>().Where(requested => !answered.Contains(requested.ApprovalId))];
	}

	/// <summary>Describes a recorded approval for the store, addressed to the execution a decision has to reach.</summary>
	private static WorkflowApprovalRequest DescribeApproval(WorkflowInstanceId instance, ApprovalRequestedRecord requested, DateTime requestedAt)
		=> new()
		{
			ApprovalId = requested.ApprovalId,
			InstanceId = instance.InstanceId,
			ExecutionId = instance.ExecutionId!,
			TaskScheduledId = requested.EventId,
			GroupName = requested.GroupName,
			Description = requested.Description,
			RequestedAt = requestedAt,
			ExpiresAt = requested.ExpiresAt,
		};

	/// <summary>Gets the instant of the turn being translated, from the marker it was stamped with.</summary>
	private static DateTime TurnTime(WorkflowReplayState state) => state.NewEvents.OfType<TurnStartedRecord>().Last().Timestamp;

	/// <summary>Adds an approval's timeout to the instant it is asked for, stopping at <see cref="DateTime.MaxValue"/> instead of overflowing.</summary>
	private static DateTime ExpiryOf(DateTime requestedAt, TimeSpan timeout)
		=> timeout < DateTime.MaxValue - requestedAt ? requestedAt + timeout : DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

	/// <summary>Records a durable-entity call in history and queues the request the entity will answer.</summary>
	/// <remarks>
	/// The two copies differ, unlike <see cref="TranslateSchedule"/>'s: only the copy sent to the entity carries
	/// the reply address. The history copy is the caller's own record of what it asked for and has no use for
	/// its own address, whereas the entity has no other way to learn it.
	/// <para>
	/// <strong>The reply address names the execution, not just the instance.</strong> Task ids restart at zero
	/// in every new execution, so a reply arriving after this caller continued as new would otherwise resolve
	/// whatever the next generation scheduled under the same id. Naming the execution lets the reply be dropped
	/// as stale (DR-5) instead, which surfaces as a call that never completes, rather than one that completes
	/// with another task's answer.
	/// </para>
	/// </remarks>
	private static void TranslateCallEntity(WorkflowReplayState state, CallEntityAction action, List<WorkflowMessage> workflowMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;

		state.AddEvent(new EntityCallScheduledRecord
		{
			EventId = action.Id,
			InstanceId = action.InstanceId,
			Name = action.OperationName,
			Input = action.Input,
		});

		workflowMessages.Add(new WorkflowMessage
		{
			// The SAME event id as the history record, which is the whole correlation mechanism: the entity
			// echoes it back as the reply's TaskScheduledId and replay matches it against the scheduled call.
			Event = new EntityCallScheduledRecord
			{
				EventId = action.Id,
				InstanceId = action.InstanceId,
				Name = action.OperationName,
				Input = action.Input,
				ReplyToInstanceId = instance.InstanceId,
				ReplyToExecutionId = instance.ExecutionId,
				TraceParent = traceParent,
				TraceState = traceState,
			},
			Instance = new WorkflowInstanceId { InstanceId = action.InstanceId },
		});
	}

	/// <summary>Records a critical section in history and sends the request to the FIRST entity in the sorted set.</summary>
	/// <remarks>
	/// One message, not one per entity: the request travels the chain, each entity locking itself and forwarding
	/// to the next, and only the last grants. Fanning out to all of them instead would acquire the set in
	/// arbitrary order and reintroduce exactly the deadlock the canonical ordering exists to prevent.
	/// </remarks>
	private static void TranslateLockEntities(WorkflowReplayState state, LockEntitiesAction action, List<WorkflowMessage> workflowMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;

		state.AddEvent(new EntityLockRequestedRecord
		{
			EventId = action.Id,
			LockSet = action.InstanceIds,
			ReplyToInstanceId = instance.InstanceId,
			TaskScheduledId = action.Id,
		});

		workflowMessages.Add(new WorkflowMessage
		{
			Event = new EntityLockRequestedRecord
			{
				EventId = -1,
				LockSet = action.InstanceIds,
				ReplyToInstanceId = instance.InstanceId,
				ReplyToExecutionId = instance.ExecutionId,
				TaskScheduledId = action.Id,
				TraceParent = traceParent,
				TraceState = traceState,
			},
			Instance = new WorkflowInstanceId { InstanceId = action.InstanceIds[0] },
		});
	}

	/// <summary>Records leaving a critical section and releases every entity in it at once.</summary>
	/// <remarks>Fanned out rather than chained, unlike acquisition: nothing is being taken, so there is no order to respect and no reason to make the last entity wait on the first.</remarks>
	private static void TranslateReleaseEntityLocks(WorkflowReplayState state, ReleaseEntityLocksAction action, List<WorkflowMessage> workflowMessages)
	{
		WorkflowInstanceId instance = state.Instance!;

		state.AddEvent(new EntityLockReleasedRecord { EventId = action.Id, LockedBy = instance.InstanceId });

		foreach (string instanceId in action.InstanceIds)
		{
			workflowMessages.Add(new WorkflowMessage
			{
				Event = new EntityLockReleasedRecord { EventId = -1, LockedBy = instance.InstanceId },
				Instance = new WorkflowInstanceId { InstanceId = instanceId },
			});
		}
	}

	/// <summary>Records a workflow's terminal completion (success, failure, termination, or cancellation) in history.</summary>
	/// <returns>The failure details this completion carried, or <see langword="null"/> for a non-failure completion, so the caller can attach it to the turn's span without recomputing it.</returns>
	private static FailureDetails? TranslateFinalCompletion(WorkflowReplayState state, CompleteWorkflowAction action, List<WorkflowMessage> workflowMessages)
	{
		state.AddEvent(new ExecutionCompletedRecord { EventId = action.Id, Result = action.Result, Status = action.Status, FailureDetails = action.FailureDetails });
		NotifyParentIfNeeded(state, action.Status, action.Result, action.FailureDetails, workflowMessages);
		return action.FailureDetails;
	}

	/// <summary>Fails a workflow whose continue-as-new chain exceeded its cap, in place of the continuation the action itself requested.</summary>
	/// <returns>The failure details this branch synthesized, so the caller can attach it to the turn's span without recomputing it.</returns>
	private static FailureDetails TranslateRunawayChainFailure(WorkflowReplayState state, CompleteWorkflowAction action, List<WorkflowMessage> workflowMessages)
	{
		FailureDetails failureDetails = new(
			errorType: "System.InvalidOperationException",
			errorMessage: $"Workflow '{state.Name}' exceeded its maximum continue-as-new chain length within a single dispatch turn.");

		state.AddEvent(new ExecutionCompletedRecord { EventId = action.Id, Result = null, Status = WorkflowStatus.Failed, FailureDetails = failureDetails });
		NotifyParentIfNeeded(state, WorkflowStatus.Failed, null, failureDetails, workflowMessages);
		return failureDetails;
	}

	private static void NotifyParentIfNeeded(WorkflowReplayState state, WorkflowStatus status, string? result, FailureDetails? failureDetails, List<WorkflowMessage> workflowMessages)
	{
		if (state.Parent is not { } parent)
		{
			return;
		}

		WorkflowEvent? notifyEvent = status switch
		{
			WorkflowStatus.Completed => new SubWorkflowCompletedRecord { EventId = -1, TaskScheduledId = parent.TaskScheduleId, Result = result },
			WorkflowStatus.Failed or WorkflowStatus.Terminated => new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = parent.TaskScheduleId, Reason = result, FailureDetails = failureDetails },
			_ => null,
		};

		if (notifyEvent is not null)
		{
			workflowMessages.Add(new WorkflowMessage { Event = notifyEvent, Instance = parent.Instance });
		}
	}

	private WorkflowReplayState TranslateContinueAsNew(WorkflowReplayState state, CompleteWorkflowAction action, string? traceParent, string? traceState, out string newExecutionId)
	{
		state.AddEvent(new ContinueAsNewRecord { EventId = action.Id, Result = action.Result, Status = WorkflowStatus.ContinuedAsNew });

		newExecutionId = Guid.NewGuid().ToString("N");
		IReadOnlyDictionary<string, string>? clonedTags = state.Tags is { } tags ? new Dictionary<string, string>(tags, StringComparer.Ordinal) : null;

		WorkflowReplayState seedState = new();
		seedState.AddEvent(new TurnStartedRecord { EventId = -1, Timestamp = TimeProvider.GetUtcNow().UtcDateTime });
		// Re-rooted from THIS turn, not carried forward from the original start. Copying the original traceparent
		// would make every generation a sibling under a span that ended long ago: an instance that continues as new
		// on a schedule would grow one unbounded trace containing every turn it will ever run, which no backend can
		// hold. Chaining generation to generation keeps the causality without the unbounded trace.
		seedState.AddEvent(new ExecutionStartedRecord
		{
			EventId = -1,
			Input = action.Result,
			Name = state.Name,
			Version = action.NewVersion ?? state.Version,
			Instance = new WorkflowInstanceId { InstanceId = state.Instance!.InstanceId, ExecutionId = newExecutionId },
			Parent = state.Parent,
			Tags = clonedTags,
			TraceParent = traceParent,
			TraceState = traceState,
			IsHidden = state.IsHidden,
			FairnessKey = state.FairnessKey,
		});

		foreach (WorkflowEvent carryOver in action.CarryoverEvents)
		{
			seedState.AddEvent(carryOver);
		}

		return seedState;
	}
}
