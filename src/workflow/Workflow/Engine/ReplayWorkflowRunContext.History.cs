// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

internal sealed partial class ReplayWorkflowRunContext
{
	/// <summary>Sets whether the workflow is currently replaying previously-persisted history.</summary>
	/// <param name="value">The new value of <see cref="IsReplaying"/>.</param>
	internal void SetIsReplaying(bool value) => _isReplaying = value;

	/// <summary>Sets the current UTC time, sourced from the most recent <see cref="TurnStartedRecord"/>.</summary>
	/// <param name="value">The new value of <see cref="CurrentUtcDateTime"/>.</param>
	internal void SetCurrentUtcDateTime(DateTime value) => _currentUtcDateTime = value;

	/// <summary>Records that the workflow's execution was terminated by an explicit termination request.</summary>
	/// <param name="terminated">The termination event.</param>
	internal void HandleExecutionTerminatedEvent(ExecutionTerminatedRecord terminated)
		=> CompleteWorkflow(terminated.Input, WorkflowStatus.Terminated);

	/// <summary>Records that the workflow body completed successfully.</summary>
	/// <param name="result">The workflow's serialized output.</param>
	internal void CompleteWorkflow(string? result) => CompleteWorkflow(result, WorkflowStatus.Completed);

	/// <summary>Records that the workflow's execution ended in failure, reusing structured failure detail already carried by <paramref name="failure"/> where available.</summary>
	/// <param name="failure">The exception that ended the workflow's execution.</param>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	internal void FailWorkflow(Exception failure)
	{
		ArgumentNullException.ThrowIfNull(failure);

		FailureDetails failureDetails = failure switch
		{
			StepFailedException stepFailed => stepFailed.FailureDetails ?? FailureDetails.FromException(failure),
			SubWorkflowFailedException subWorkflowFailed => subWorkflowFailed.FailureDetails ?? FailureDetails.FromException(failure),
			_ => FailureDetails.FromException(failure),
		};

		CompleteWorkflow(failure.Message, WorkflowStatus.Failed, failureDetails);
	}

	/// <summary>Records that a step task was confirmed scheduled, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="scheduled">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="ScheduleStepAction"/> exists, or it does not match <paramref name="scheduled"/>.</exception>
	internal void HandleStepScheduledEvent(StepScheduledRecord scheduled)
	{
		int taskId = scheduled.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "a step task", $"named '{scheduled.Name}' (version '{scheduled.Version}')");
		if (action is not ScheduleStepAction currentAction)
		{
			throw NonDeterministic(taskId, "a step task", $"named '{scheduled.Name}'", action);
		}

		if (!string.Equals(scheduled.Name, currentAction.Name, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution scheduled a step task named '{scheduled.Name}' at sequence {taskId}, but the current replay scheduled '{currentAction.Name}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Records that a durable timer was confirmed created, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="timerCreated">The confirming history event.</param>
	/// <remarks>
	/// A confirmed deadline also refreshes <see cref="_deadlineTimerId"/>
	/// to this record's id — the mechanism that rebuilds "the latest active deadline across every prior turn" on
	/// each fresh replay, since <see cref="_deadlineTimerId"/> otherwise starts <see langword="null"/> every turn.
	/// A later deadline record in <c>PastEvents</c> — a genuine re-<see cref="SetDeadline"/> call in some earlier
	/// generation of this same turn sequence — is processed after this one and correctly wins.
	/// <para>
	/// Histories persisted before the dispatcher copied the flag record a deadline as a plain timer. Such a record
	/// confirms a pending deadline when it carries the same instant and is the only timer history has under its id.
	/// A second record under the id means a replay already rejected the first and failed the execution, recording the
	/// deadline again along with whatever else it had not confirmed: that history stays rejected, since accepting the
	/// first record would only move the mismatch further on, after the body had asked for more work.
	/// </para>
	/// </remarks>
	/// <exception cref="NonDeterministicWorkflowException">
	/// No matching pending <see cref="CreateTimerAction"/> exists and <paramref name="timerCreated"/>'s id is not a
	/// known legacy same-turn cancellation (see <see cref="_cancelledUnrecordedTimerIds"/>), or the matching
	/// action's <see cref="CreateTimerAction.EventName"/> or <see cref="CreateTimerAction.IsExecutionDeadline"/>
	/// does not match <paramref name="timerCreated"/>'s.
	/// </exception>
	internal void HandleTimerCreatedEvent(TimerCreatedRecord timerCreated)
	{
		int taskId = timerCreated.EventId;

		// A pre-fix instance can carry a genuine TimerCreatedRecord at an id this replay withdrew before ever
		// reaching this event -- see _cancelledUnrecordedTimerIds' own remarks. Expected, not a divergence.
		if (_cancelledUnrecordedTimerIds.Remove(taskId))
		{
			return;
		}

		WorkflowAction action = RequirePendingAction(taskId, "a timer task", "scheduled");
		if (action is not CreateTimerAction currentAction)
		{
			throw NonDeterministic(taskId, "a timer task", "scheduled", action);
		}

		// Catches, for example, code changed from ReceiveEvent("A", timeout) to ReceiveEvent("B", timeout) at the
		// same call site: the replayed timer would otherwise be silently misattributed to the wrong receive.
		if (!string.Equals(timerCreated.EventName, currentAction.EventName, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution scheduled a timer task at sequence {taskId} for receive event '{timerCreated.EventName}', but the current replay scheduled one for '{currentAction.EventName}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		if (timerCreated.IsExecutionDeadline != currentAction.IsExecutionDeadline && !IsUnflaggedDeadline(timerCreated, currentAction))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution scheduled a timer task at sequence {taskId} with IsExecutionDeadline={timerCreated.IsExecutionDeadline}, but the current replay scheduled one with IsExecutionDeadline={currentAction.IsExecutionDeadline} at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		if (currentAction.IsExecutionDeadline)
		{
			_deadlineTimerId = taskId;
		}

		if (timerCreated.RetryAttempt is not null && _retryDelays.TryGetValue(taskId, out RetryScope? retry))
		{
			_recordedRetries.Add(retry);
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Fails the turn if a call disagreed with history over a global step.</summary>
	/// <exception cref="NonDeterministicWorkflowException">A call recorded such a disagreement.</exception>
	/// <remarks>
	/// The disagreement is only recorded where it is found, and thrown from here, outside the workflow's own code, so
	/// that nothing the workflow catches can hide it. Work history already records under a task id is not asked for a
	/// second time by the turn that fails the run: replay stops before it reaches the record that would confirm it.
	/// </remarks>
	internal void ThrowIfGlobalStepMismatch()
	{
		if (_globalStepMismatch is not { } mismatch)
		{
			return;
		}

		foreach (int taskId in _recordedTaskIds)
		{
			_pendingActions.Remove(taskId);
		}

		throw mismatch;
	}

	/// <summary>A task nothing completes, which parks the code awaiting it until the turn fails.</summary>
	private static Task<T> Never<T>() => new TaskCompletionSource<T>().Task;

	/// <summary>Takes the next task id for a call that is not a global step.</summary>
	/// <param name="request">What the call asks for, named in the failure.</param>
	/// <param name="taskId">The task id taken.</param>
	/// <returns><see langword="false"/> when a global step result holds the id, so the call must ask for nothing.</returns>
	private bool TryTakeTaskId(string request, out int taskId)
	{
		taskId = _nextTaskId++;
		if (!_globalResults.TryGetValue(taskId, out GlobalStepResult? held))
		{
			return true;
		}

		RecordGlobalStepMismatch(
			$"A previous execution gave task id {taskId} to global step '{held.Step}' (call '{held.Name}'), but the current replay used that task id for {request}.");
		return false;
	}

	private void RecordGlobalStepMismatch(string message)
		=> _globalStepMismatch ??= new NonDeterministicWorkflowException($"{message} Was the workflow code changed after this instance had already started running?");

	/// <summary>Answers a call of a global step, from history or by computing the result.</summary>
	/// <remarks>
	/// A call that throws takes no task id, and every replay of it throws again: cancellation, the name and the input are
	/// checked first. Whether the workflow is replaying plays no part: the call computes wherever history holds neither a
	/// result nor a task under its id.
	/// </remarks>
	private Task<TResult> ScheduleGlobalStep<TResult>(string step, StepScheduleOptions options, object?[] parameters)
	{
		options.AbandonToken?.ThrowIfCancellationRequested();

		if (!string.Equals(step, WorkflowGlobalSteps.HASH, StringComparison.Ordinal))
		{
			int unanswered = _nextTaskId++;
			RecordGlobalStepMismatch($"The workflow called global step '{step}' at task id {unanswered}, which this engine does not have.");
			return Never<TResult>();
		}

		if (parameters is not [string name, var input])
		{
			throw new ArgumentException($"Global step '{step}' takes the name of the call and its input.", nameof(parameters));
		}

		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, WorkflowGlobalSteps.MAX_CALL_NAME_LENGTH, nameof(name));
		CanonicalJson.RequireWellFormed(name);

		if (!typeof(TResult).IsAssignableFrom(typeof(string)))
		{
			throw new ArgumentException($"Global step '{step}' returns a string, not a {typeof(TResult)}.", nameof(step));
		}

		string canonicalInput = CanonicalJson.Serialize(input);

		int taskId = _nextTaskId++;
		string call = $"global step '{step}' (call '{name}') at task id {taskId}";
		if (_globalResults.TryGetValue(taskId, out GlobalStepResult? held))
		{
			if (string.Equals(held.Step, step, StringComparison.Ordinal) && string.Equals(held.Name, name, StringComparison.Ordinal))
			{
				return Task.FromResult((TResult)(object)held.Result);
			}

			RecordGlobalStepMismatch($"The current replay called {call}, where a previous execution called global step '{held.Step}' (call '{held.Name}').");
		}
		else if (_recordedTaskIds.Contains(taskId))
		{
			RecordGlobalStepMismatch($"The current replay called {call}, but history records another task under that task id.");
		}
		else if (_newGlobalResults.Count >= WorkflowGlobalSteps.MAX_RESULTS_PER_TURN)
		{
			RecordGlobalStepMismatch($"The current turn called {call}, after computing the {WorkflowGlobalSteps.MAX_RESULTS_PER_TURN} global step results one turn may compute.");
		}
		else
		{
			string result = WorkflowGlobalSteps.ComputeHash(Instance, taskId, _currentUtcDateTime, name, canonicalInput);
			_newGlobalResults.Add(new GlobalStepResult { TaskId = taskId, Step = step, Name = name, Result = result });
			return Task.FromResult((TResult)(object)result);
		}

		return Never<TResult>();
	}

	/// <summary>Gives every retry loop history records a numbered delay of its whole budget again, as of the current turn.</summary>
	/// <remarks>
	/// Called when replay reaches the record of an operator cutting history, by a rewind or a run again from a task.
	/// Everything recorded after it was decided
	/// with the budgets started again, so every later replay decides the same way. A loop whose delays history records
	/// without an attempt number keeps the budget it had, as it did when its history was written.
	/// </remarks>
	internal void RestartRetryBudgets()
	{
		foreach (RetryScope retry in _recordedRetries)
		{
			retry.Restart(_currentUtcDateTime);
		}

		// A step such a loop has already asked for, and that is about to be recorded, is its first attempt now.
		foreach ((int taskId, RetryScope retry) in _retriedSteps)
		{
			if (_recordedRetries.Contains(retry) && _pendingActions.TryGetValue(taskId, out WorkflowAction? action) && action is ScheduleStepAction step)
			{
				step.Attempt = 1;
			}
		}
	}

	/// <summary>Determines whether a timer record without the deadline flag is the pending deadline, persisted before the flag was copied onto it.</summary>
	private bool IsUnflaggedDeadline(TimerCreatedRecord recorded, CreateTimerAction pending)
	{
		// A record is read back as UTC; the action holds whatever the caller passed.
		DateTime deadline = pending.FireAt.Kind == DateTimeKind.Local ? pending.FireAt.ToUniversalTime() : pending.FireAt;

		return pending.IsExecutionDeadline
			&& !recorded.IsExecutionDeadline
			&& recorded.FireAt == deadline
			&& _timerIdsRecordedOnce.Contains(recorded.EventId);
	}

	/// <summary>Records that an approval was confirmed requested, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="requested">The confirming history event.</param>
	/// <remarks>This is where an awaited approval learns its id, which a decision has to name and a withdrawal has to quote.</remarks>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="RequestApprovalAction"/> exists, or it asks a different group.</exception>
	internal void HandleApprovalRequestedEvent(ApprovalRequestedRecord requested)
	{
		int taskId = requested.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "an approval", $"from group '{requested.GroupName}'");
		if (action is not RequestApprovalAction currentAction)
		{
			throw NonDeterministic(taskId, "an approval", $"from group '{requested.GroupName}'", action);
		}

		if (!string.Equals(requested.GroupName, currentAction.GroupName, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution asked group '{requested.GroupName}' for an approval at sequence {taskId}, but the current replay asked '{currentAction.GroupName}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);

		if (_openApprovals.TryGetValue(taskId, out OpenApproval? approval))
		{
			approval.ApprovalId = requested.ApprovalId;
		}
	}

	/// <summary>Resolves a decided approval's awaiter.</summary>
	/// <param name="resolved">The decision.</param>
	/// <remarks>
	/// Matched by task id and then by approval id, never by name. A rewind asks again under the same task id with a new
	/// approval id, so a decision on the superseded request must find no one waiting for it.
	/// </remarks>
	internal void HandleApprovalResolvedEvent(ApprovalResolvedRecord resolved)
	{
		if (_openApprovals.TryGetValue(resolved.TaskScheduledId, out OpenApproval? approval)
			&& string.Equals(approval.ApprovalId, resolved.ApprovalId, StringComparison.Ordinal))
		{
			_openApprovals.Remove(resolved.TaskScheduledId);
			approval.Decision.SetResult(resolved);
		}
	}

	/// <summary>Records that an approval's withdrawal was confirmed, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="canceled">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="CancelApprovalAction"/> exists, or it withdraws a different approval.</exception>
	internal void HandleApprovalCanceledEvent(ApprovalCanceledRecord canceled)
	{
		int taskId = canceled.EventId;
		string descriptor = $"of the approval requested at sequence {canceled.TaskScheduledId}";
		WorkflowAction action = RequirePendingAction(taskId, "a withdrawal", descriptor);
		if (action is not CancelApprovalAction currentAction || currentAction.ApprovalTaskId != canceled.TaskScheduledId)
		{
			throw NonDeterministic(taskId, "a withdrawal", descriptor, action);
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Records that a sub-workflow instance was confirmed created, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="subCreated">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="CreateSubWorkflowAction"/> exists, or it does not match <paramref name="subCreated"/>.</exception>
	internal void HandleSubWorkflowCreatedEvent(SubWorkflowCreatedRecord subCreated)
	{
		int taskId = subCreated.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "a sub-workflow task", $"named '{subCreated.Name}' (instance '{subCreated.InstanceId}')");
		if (action is not CreateSubWorkflowAction currentAction)
		{
			throw NonDeterministic(taskId, "a sub-workflow task", $"named '{subCreated.Name}'", action);
		}

		if (!string.Equals(subCreated.Name, currentAction.Name, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution created a sub-workflow named '{subCreated.Name}' at sequence {taskId}, but the current replay created '{currentAction.Name}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}
}
