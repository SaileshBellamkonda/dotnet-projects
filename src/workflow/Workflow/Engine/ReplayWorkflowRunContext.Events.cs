// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

internal sealed partial class ReplayWorkflowRunContext
{
	/// <summary>Records that an external event send was confirmed, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="eventSent">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="SendEventAction"/> exists, or it does not match <paramref name="eventSent"/>.</exception>
	internal void HandleEventSentEvent(EventSentRecord eventSent)
	{
		int taskId = eventSent.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "a send-event task", $"named '{eventSent.Name}'");
		if (action is not SendEventAction currentAction)
		{
			throw NonDeterministic(taskId, "a send-event task", $"named '{eventSent.Name}'", action);
		}

		if (!string.Equals(eventSent.Name, currentAction.EventName, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution sent an event named '{eventSent.Name}' at sequence {taskId}, but the current replay sent '{currentAction.EventName}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Stops waiting for an approval whose token was canceled, and keeps it from being, or staying, open.</summary>
	/// <remarks>
	/// A request still pending was never recorded, so withdrawing the action means nothing is ever opened. One already
	/// recorded is open in the store, which only an action can close; that action takes a task id like any other. Both
	/// happen before the awaiting code resumes, so its own actions follow the withdrawal.
	/// </remarks>
	private void CancelApproval(int taskId, CancellationToken cancellationToken)
	{
		if (!_openApprovals.Remove(taskId, out OpenApproval? approval))
		{
			return;
		}

		if (!_pendingActions.Remove(taskId) && approval.ApprovalId is { } approvalId && TryTakeTaskId("the withdrawal of an approval", out int cancelTaskId))
		{
			_pendingActions[cancelTaskId] = new CancelApprovalAction { Id = cancelTaskId, ApprovalTaskId = taskId, ApprovalId = approvalId };
		}

		approval.Decision.TrySetCanceled(cancellationToken);
	}

	/// <summary>Emits the release for a critical section this workflow is leaving.</summary>
	/// <remarks>Recorded as an action like any other, so it replays deterministically and is not re-sent on a second pass.</remarks>
	private void ReleaseEntityLocks(IReadOnlyList<string> instanceIds)
	{
		if (!TryTakeTaskId("the release of an entity lock", out int taskId))
		{
			return;
		}

		_pendingActions[taskId] = new ReleaseEntityLocksAction { Id = taskId, InstanceIds = instanceIds };
	}

	/// <summary>Records that a lock request was confirmed sent, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="requested">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="LockEntitiesAction"/> exists, or it locks a different set.</exception>
	internal void HandleEntityLockRequestedEvent(EntityLockRequestedRecord requested)
	{
		int taskId = requested.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "an entity lock", $"over [{string.Join(", ", requested.LockSet)}]");
		if (action is not LockEntitiesAction currentAction)
		{
			throw NonDeterministic(taskId, "an entity lock", $"over [{string.Join(", ", requested.LockSet)}]", action);
		}

		if (!requested.LockSet.SequenceEqual(currentAction.InstanceIds, StringComparer.Ordinal))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution locked [{string.Join(", ", requested.LockSet)}] at sequence {taskId}, but the current replay locked [{string.Join(", ", currentAction.InstanceIds)}] at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Records that a lock release was confirmed sent, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="released">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="ReleaseEntityLocksAction"/> exists.</exception>
	internal void HandleEntityLockReleasedEvent(EntityLockReleasedRecord released)
	{
		int taskId = released.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "an entity lock release", $"by '{released.LockedBy}'");
		if (action is not ReleaseEntityLocksAction)
		{
			throw NonDeterministic(taskId, "an entity lock release", $"by '{released.LockedBy}'", action);
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Resolves a granted critical section, waking the workflow that asked for it.</summary>
	/// <param name="granted">The grant event.</param>
	internal void HandleEntityLockGrantedEvent(EntityLockGrantedRecord granted)
	{
		if (_openTasks.Remove(granted.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetResult(null);
		}
	}

	/// <summary>Records that a durable-entity call was confirmed scheduled, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="scheduled">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="CallEntityAction"/> exists, or it does not match <paramref name="scheduled"/>.</exception>
	/// <remarks>
	/// The check that a <em>signal</em> was not silently edited into a <em>call</em>: the recorded event type is
	/// <see cref="EntityCallScheduledRecord"/> and the replayed action must be a <see cref="CallEntityAction"/>,
	/// so swapping one for the other at the same sequence fails here instead of parking an awaiter nothing will
	/// ever resolve.
	/// </remarks>
	internal void HandleEntityCallScheduledEvent(EntityCallScheduledRecord scheduled)
	{
		int taskId = scheduled.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "an entity call", $"'{scheduled.Name}' on '{scheduled.InstanceId}'");
		if (action is not CallEntityAction currentAction)
		{
			throw NonDeterministic(taskId, "an entity call", $"'{scheduled.Name}' on '{scheduled.InstanceId}'", action);
		}

		if (!string.Equals(scheduled.InstanceId, currentAction.InstanceId, StringComparison.Ordinal)
			|| !string.Equals(scheduled.Name, currentAction.OperationName, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution called '{scheduled.Name}' on entity '{scheduled.InstanceId}' at sequence {taskId}, but the current replay called '{currentAction.OperationName}' on '{currentAction.InstanceId}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Resolves a completed entity call's reply, waking its awaiter.</summary>
	/// <param name="completed">The completion event.</param>
	internal void HandleEntityCallCompletedEvent(EntityCallCompletedRecord completed)
	{
		if (_openTasks.Remove(completed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetResult(completed.Result);
		}
	}

	/// <summary>Faults a failed entity call's awaiter with an <see cref="EntityCallFailedException"/>.</summary>
	/// <param name="failed">The failure event.</param>
	internal void HandleEntityCallFailedEvent(EntityCallFailedRecord failed)
	{
		if (_openTasks.Remove(failed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetException(new EntityCallFailedException(
				failed.TaskScheduledId, task.Name!, task.Version ?? string.Empty, failed.Reason ?? "The entity call failed.", failed.FailureDetails));
		}
	}

	/// <summary>
	/// Delivers an external event: to both <see cref="WorkflowDefinition.HandleExternalEvent"/> and the oldest
	/// outstanding <see cref="ReceiveEvent{T}"/> waiter for its name (buffering it if none is waiting), or —
	/// instead of either — into a pending continue-as-new's carryover, per <paramref name="skipCarryOverEvents"/>.
	/// </summary>
	/// <param name="eventRaised">The event.</param>
	/// <param name="skipCarryOverEvents">Whether external events should never be carried over into a continue-as-new's next generation.</param>
	/// <param name="definition">The workflow definition to deliver the event to.</param>
	internal void HandleEventRaisedEvent(EventRaisedRecord eventRaised, bool skipCarryOverEvents, WorkflowDefinition definition)
	{
		if (skipCarryOverEvents || _pendingContinueAsNew is null)
		{
			definition.HandleExternalEvent(this, eventRaised.Name, eventRaised.Input);
			DispatchToReceivers(eventRaised);
		}
		else
		{
			_pendingContinueAsNew.CarryoverEvents.Add(eventRaised);
		}
	}

	/// <summary>Resolves a completed step task's result, waking its awaiter.</summary>
	/// <param name="completed">The completion event.</param>
	internal void HandleStepCompletedEvent(StepCompletedRecord completed)
	{
		if (_openTasks.Remove(completed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetResult(completed.Result);
		}
	}

	/// <summary>Faults a failed step task's awaiter with an <see cref="StepFailedException"/>.</summary>
	/// <param name="failed">The failure event.</param>
	internal void HandleStepFailedEvent(StepFailedRecord failed)
	{
		if (_openTasks.Remove(failed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetException(new StepFailedException(
				failed.TaskScheduledId, task.Name!, task.Version, failed.Reason ?? "The step failed.", failed.FailureDetails));
		}
	}

	/// <summary>Resolves a completed sub-workflow task's result, waking its awaiter.</summary>
	/// <param name="completed">The completion event.</param>
	internal void HandleSubWorkflowCompletedEvent(SubWorkflowCompletedRecord completed)
	{
		if (_openTasks.Remove(completed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetResult(completed.Result);
		}
	}

	/// <summary>Faults a failed sub-workflow task's awaiter with a <see cref="SubWorkflowFailedException"/>.</summary>
	/// <param name="failed">The failure event.</param>
	internal void HandleSubWorkflowFailedEvent(SubWorkflowFailedRecord failed)
	{
		if (_openTasks.Remove(failed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetException(new SubWorkflowFailedException(
				failed.TaskScheduledId, task.Name!, task.Version, failed.Reason ?? "The sub-workflow failed.", failed.FailureDetails));
		}
	}

	/// <summary>Resolves a fired timer's awaiter, or fails the execution if the firing timer is the current deadline.</summary>
	/// <param name="timerFired">The firing event.</param>
	/// <remarks>
	/// A deadline timer registers no <see cref="OpenTask"/> — <see cref="SetDeadline"/> never creates one, since
	/// nothing awaits it — so it is checked first, ahead of the ordinary open-task removal below which would
	/// otherwise simply miss it. <see cref="CompleteWorkflow(string?)"/>'s own
	/// <see cref="_executionCompletedOrTerminated"/> guard already makes a deadline firing after the body
	/// legitimately finished in the same batch a safe no-op.
	/// </remarks>
	internal void HandleTimerFiredEvent(TimerFiredRecord timerFired)
	{
		if (timerFired.TimerId == _deadlineTimerId)
		{
			FailWorkflow(new ExecutionDeadlineExceededException(timerFired.FireAt));
			return;
		}

		if (_openTasks.Remove(timerFired.TimerId, out OpenTask? task))
		{
			task.Result.SetResult(string.Empty);
		}
	}

	/// <summary>Buffers an event that arrived while the workflow is suspended, for replay once it resumes.</summary>
	/// <param name="workflowEvent">The event to buffer.</param>
	internal void HandleEventWhileSuspended(WorkflowEvent workflowEvent)
	{
		if (workflowEvent.EventType != WorkflowEventType.ExecutionSuspended)
		{
			_eventsWhileSuspended.Enqueue(workflowEvent);
		}
	}

	/// <summary>Suspends the workflow, moving any actions already pending this turn aside until it resumes.</summary>
	/// <param name="suspended">The suspension event.</param>
	internal void HandleExecutionSuspendedEvent(ExecutionSuspendedRecord suspended)
	{
		_suspendedActions ??= new SortedDictionary<int, WorkflowAction>(_pendingActions);
		_pendingActions.Clear();
	}

	/// <summary>Resumes the workflow, restoring any actions set aside at suspension and replaying any events buffered while suspended.</summary>
	/// <param name="resumed">The resumption event.</param>
	/// <param name="eventProcessor">The callback used to replay a buffered event.</param>
	internal void HandleExecutionResumedEvent(ExecutionResumedRecord resumed, Action<WorkflowEvent> eventProcessor)
	{
		if (_suspendedActions is not null)
		{
			foreach (KeyValuePair<int, WorkflowAction> pair in _suspendedActions)
			{
				_pendingActions[pair.Key] = pair.Value;
			}

			_suspendedActions = null;
		}

		while (_eventsWhileSuspended.Count > 0)
		{
			eventProcessor(_eventsWhileSuspended.Dequeue());
		}
	}

	private void CompleteWorkflow(string? result, WorkflowStatus status, FailureDetails? failureDetails = null)
	{
		int taskId = _nextTaskId++;
		CompleteWorkflowAction action;

		if (status == WorkflowStatus.Completed && _pendingContinueAsNew is not null)
		{
			action = _pendingContinueAsNew;
			action.Id = taskId;
		}
		else
		{
			if (_executionCompletedOrTerminated)
			{
				return;
			}

			_executionCompletedOrTerminated = true;
			action = new CompleteWorkflowAction { Id = taskId, Status = status, Result = result, FailureDetails = failureDetails };
		}

		_pendingActions[taskId] = action;
	}
}
