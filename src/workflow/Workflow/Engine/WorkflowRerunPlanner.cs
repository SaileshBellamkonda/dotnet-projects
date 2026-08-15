// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Works out what running a finished execution again from one of its tasks does: which tasks run again, what is kept,
/// or why it cannot be done.
/// </summary>
/// <remarks>
/// <see cref="WorkflowDispatcher"/> applies this plan, so a caller can use it to show what a run again would do before
/// asking for one. The dispatcher also replays the kept history with the registered workflow, which only it can, and may
/// refuse then.
/// <para>
/// A history has no dependency graph, so what comes after a task is judged by turns: the picked task and every task
/// recorded in a later turn run again, and the tasks recorded in the same turn or an earlier one keep their results,
/// whenever those arrived. A kept approval nobody decided or withdrew is asked again; in a failed or terminated
/// execution, so is any kept task that never got a result.
/// </para>
/// </remarks>
public static class WorkflowRerunPlanner
{
	/// <summary>Plans running an execution again from a task.</summary>
	/// <param name="history">The execution's whole history in stored order: an event's index is its sequence number.</param>
	/// <param name="sequenceNumber">The sequence number of the record that scheduled the picked step, sub-workflow, entity call or approval.</param>
	/// <param name="utcNow">The current UTC instant, which an execution deadline is checked against.</param>
	/// <returns>The plan; its <see cref="WorkflowRerunPlan.Refusal"/> says why it cannot be done when it cannot.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="history"/> is <see langword="null"/>.</exception>
	public static WorkflowRerunPlan Plan(IReadOnlyList<WorkflowEvent> history, long sequenceNumber, DateTime utcNow)
		=> Plan(history, [], sequenceNumber, utcNow);

	/// <summary>Plans running an execution again from a task, counting what reached it after it finished.</summary>
	/// <param name="history">The execution's persisted history.</param>
	/// <param name="arrived">What reached the execution after it finished and is not yet part of that history.</param>
	/// <param name="sequenceNumber">The sequence number of the record that scheduled the picked task.</param>
	/// <param name="utcNow">The current UTC instant.</param>
	/// <returns>The plan.</returns>
	internal static WorkflowRerunPlan Plan(IReadOnlyList<WorkflowEvent> history, IReadOnlyList<WorkflowEvent> arrived, long sequenceNumber, DateTime utcNow)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentNullException.ThrowIfNull(arrived);

		WorkflowReplayState state = new(history);
		if (state.ExecutionStartedEvent is not { Instance: { } instance } started)
		{
			return Refuse(WorkflowRerunRefusal.InstanceNotFound, "The history records no execution.");
		}

		if (state.Status is not (WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated))
		{
			return Refuse(WorkflowRerunRefusal.NotFinished, $"Only a completed, failed or terminated execution can be run again; this one is {state.Status}.");
		}

		if (EntityInstanceId.TryParse(instance.InstanceId, out _, out _))
		{
			return Refuse(WorkflowRerunRefusal.EntityInstance, $"'{instance.InstanceId}' is a durable entity, which has no tasks to run again.");
		}

		if (started.Parent is { } parent)
		{
			return Refuse(WorkflowRerunRefusal.SubWorkflowInstance, $"'{instance.InstanceId}' is a sub-workflow of '{parent.Instance.InstanceId}'; run that one again instead.");
		}

		if (sequenceNumber < 0 || sequenceNumber >= history.Count || !IsTask(history[(int)sequenceNumber]))
		{
			return Refuse(WorkflowRerunRefusal.NotATask, $"Sequence number {sequenceNumber} names no record that scheduled a step, sub-workflow, entity call or approval.");
		}

		int picked = (int)sequenceNumber;
		int turnStart = picked;
		while (turnStart > 0 && history[turnStart] is not TurnStartedRecord)
		{
			turnStart--;
		}

		int turnEnd = picked + 1;
		while (turnEnd < history.Count && history[turnEnd] is not TurnStartedRecord)
		{
			turnEnd++;
		}

		List<WorkflowEvent> before = [.. history.Take(turnEnd)];
		List<WorkflowEvent> after = [.. history.Skip(turnEnd)];
		if (before.Exists(static recorded => recorded is ExecutionCompletedRecord or ExecutionTerminatedRecord))
		{
			return Refuse(WorkflowRerunRefusal.StartedInFinalTurn, "The task was recorded by the turn that ended the execution; pick an earlier one.");
		}

		if (before.FindLast(static recorded => recorded is ExecutionSuspendedRecord or ExecutionResumedRecord) is ExecutionSuspendedRecord)
		{
			return Refuse(WorkflowRerunRefusal.NotReplayable, "The task was recorded while the execution was suspended.");
		}

		List<WorkflowEvent> everything = [.. history, .. arrived];
		HashSet<int> removed = FindTasksToAskAgain(before, everything, state.Status == WorkflowStatus.Completed);
		removed.Add(picked);
		List<WorkflowEvent> kept = [.. before.Where((_, index) => !removed.Contains(index))];

		// A section entered in what is kept has to have been left there too: nothing would take the lock again.
		HashSet<int> failedCalls = [.. everything.OfType<EntityCallFailedRecord>().Select(static failed => failed.TaskScheduledId)];
		if (kept.OfType<EntityLockRequestedRecord>().Count(request => !failedCalls.Contains(request.EventId)) > kept.OfType<EntityLockReleasedRecord>().Count())
		{
			return Refuse(WorkflowRerunRefusal.CriticalSectionOpen, "The task was asked for while a critical section was open; pick a task from before the section was entered.");
		}

		HashSet<string> lineage = new(StringComparer.Ordinal) { instance.ExecutionId ?? string.Empty };
		lineage.UnionWith(started.RewoundFromExecutionIds ?? []);
		lineage.UnionWith(started.RerunFromExecutionIds ?? []);
		IEnumerable<WorkflowEvent> runAgain = removed.Order().Select(index => before[index]).Concat(after);
		if (runAgain.OfType<SubWorkflowCreatedRecord>().FirstOrDefault(sub => !IsAssignedInstanceId(sub, lineage)) is { } chosen)
		{
			return Refuse(WorkflowRerunRefusal.SubWorkflowInstanceIdChosen, $"Sub-workflow '{chosen.Name}' would run again, but the workflow named its instance '{chosen.InstanceId}', which already exists.");
		}

		DateTime? deadline = kept.OfType<TimerCreatedRecord>().LastOrDefault(static timer => timer.IsExecutionDeadline)?.FireAt ?? started.Deadline;
		if (deadline <= utcNow)
		{
			return Refuse(WorkflowRerunRefusal.DeadlinePassed, string.Create(CultureInfo.InvariantCulture, $"The execution deadline {deadline:O} has passed."));
		}

		List<EntityLockRequestedRecord> laterLocks = [.. after.OfType<EntityLockRequestedRecord>()];
		HashSet<int> fired = [.. kept.OfType<TimerFiredRecord>().Select(static timer => timer.TimerId)];

		return new WorkflowRerunPlan
		{
			Picked = history[picked],
			PickedTurnTime = history[turnStart].Timestamp,
			KeptHistory = kept,
			Inputs = FindInputs(kept, [.. after, .. arrived]),
			PendingTimers = [.. kept.OfType<TimerCreatedRecord>().Where(timer => !fired.Contains(timer.EventId))],
			LocksToRelease = laterLocks.Count > after.OfType<EntityLockReleasedRecord>().Count()
				? [.. laterLocks.SelectMany(static request => request.LockSet).Distinct(StringComparer.Ordinal)]
				: [],
			TasksToRun =
			[
				.. Enumerable.Range(0, history.Count)
					.Where(index => index < turnEnd ? removed.Contains(index) : IsTask(history[index]))
					.Select(index => Describe(index, history[index])),
			],
		};
	}

	/// <summary>Makes a plan that only says why the execution cannot be run again.</summary>
	internal static WorkflowRerunPlan Refuse(WorkflowRerunRefusal refusal, string reason) => new() { Refusal = refusal, RefusalReason = reason };

	/// <summary>Determines whether a record scheduled something that can be picked and run again.</summary>
	private static bool IsTask(WorkflowEvent recorded)
		=> recorded is StepScheduledRecord or SubWorkflowCreatedRecord or EntityCallScheduledRecord or ApprovalRequestedRecord;

	private static WorkflowRerunTask Describe(int sequenceNumber, WorkflowEvent recorded)
		=> new()
		{
			SequenceNumber = sequenceNumber,
			TaskId = recorded.EventId,
			Kind = recorded.EventType,
			Name = recorded switch
			{
				StepScheduledRecord step => step.Name,
				SubWorkflowCreatedRecord sub => sub.Name ?? string.Empty,
				EntityCallScheduledRecord call => call.Name,
				ApprovalRequestedRecord approval => approval.GroupName,
				_ => string.Empty,
			},
		};

	/// <summary>Gets the id of the task an event answers, or <see langword="null"/> if it answers none.</summary>
	private static int? AnsweredTaskId(WorkflowEvent recorded)
		=> recorded switch
		{
			StepCompletedRecord completed => completed.TaskScheduledId,
			StepFailedRecord failed => failed.TaskScheduledId,
			SubWorkflowCompletedRecord completed => completed.TaskScheduledId,
			SubWorkflowFailedRecord failed => failed.TaskScheduledId,
			EntityCallCompletedRecord completed => completed.TaskScheduledId,
			EntityCallFailedRecord failed => failed.TaskScheduledId,
			EntityLockGrantedRecord granted => granted.TaskScheduledId,
			_ => null,
		};

	/// <summary>Finds the kept tasks that would wait forever, by their position in history.</summary>
	/// <remarks>
	/// A finished execution's approvals are all closed, so one nobody decided or withdrew has to be asked again. A task
	/// of a failed or terminated execution that never got a result has to run again too: a result that arrives now is
	/// addressed to the execution run again and is dropped. A completed execution waited for everything it still wanted.
	/// </remarks>
	private static HashSet<int> FindTasksToAskAgain(List<WorkflowEvent> before, List<WorkflowEvent> everything, bool completed)
	{
		HashSet<int> answered = [.. everything.Select(AnsweredTaskId).OfType<int>()];
		HashSet<string> decided = everything.OfType<ApprovalResolvedRecord>().Select(static resolved => resolved.ApprovalId).ToHashSet(StringComparer.Ordinal);
		HashSet<string> withdrawn = before.OfType<ApprovalCanceledRecord>().Select(static canceled => canceled.ApprovalId).ToHashSet(StringComparer.Ordinal);

		HashSet<int> unanswered = [];
		for (int index = 0; index < before.Count; index++)
		{
			bool waiting = before[index] switch
			{
				ApprovalRequestedRecord requested => !decided.Contains(requested.ApprovalId) && !withdrawn.Contains(requested.ApprovalId),
				StepScheduledRecord or SubWorkflowCreatedRecord or EntityCallScheduledRecord => !completed && !answered.Contains(before[index].EventId),
				_ => false,
			};

			if (waiting)
			{
				unanswered.Add(index);
			}
		}

		return unanswered;
	}

	/// <summary>Finds what arrived after the kept history that the new execution has to be given, in order.</summary>
	/// <remarks>
	/// The first answer to each kept task and approval that has none in the kept history, and every external event. A
	/// fired timer is not among them: the pending timers are set again instead.
	/// </remarks>
	private static List<WorkflowEvent> FindInputs(List<WorkflowEvent> kept, List<WorkflowEvent> later)
	{
		HashSet<int> waiting = [.. kept
			.Where(static recorded => recorded is StepScheduledRecord or SubWorkflowCreatedRecord or EntityCallScheduledRecord or EntityLockRequestedRecord)
			.Select(static recorded => recorded.EventId)];
		waiting.ExceptWith(kept.Select(AnsweredTaskId).OfType<int>());

		HashSet<string> awaitedApprovals = kept.OfType<ApprovalRequestedRecord>().Select(static requested => requested.ApprovalId).ToHashSet(StringComparer.Ordinal);
		awaitedApprovals.ExceptWith(kept.OfType<ApprovalResolvedRecord>().Select(static resolved => resolved.ApprovalId));
		awaitedApprovals.ExceptWith(kept.OfType<ApprovalCanceledRecord>().Select(static canceled => canceled.ApprovalId));

		List<WorkflowEvent> inputs = [];
		foreach (WorkflowEvent arrived in later)
		{
			bool delivered = arrived switch
			{
				EventRaisedRecord => true,
				ApprovalResolvedRecord resolved => awaitedApprovals.Remove(resolved.ApprovalId),
				_ => AnsweredTaskId(arrived) is { } taskId && waiting.Remove(taskId),
			};

			if (delivered)
			{
				inputs.Add(arrived);
			}
		}

		return inputs;
	}

	/// <summary>Determines whether a sub-workflow's instance id is the one the engine assigns, which a run again assigns afresh.</summary>
	private static bool IsAssignedInstanceId(SubWorkflowCreatedRecord sub, HashSet<string> lineage)
		=> lineage.Any(executionId => string.Equals(sub.InstanceId, string.Create(CultureInfo.InvariantCulture, $"{executionId}:{sub.EventId}"), StringComparison.Ordinal));
}
