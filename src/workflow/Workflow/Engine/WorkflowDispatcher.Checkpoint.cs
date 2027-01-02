// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcher
{
	/// <summary>Reads the workflow name to tag a metric with, without ever throwing.</summary>
	/// <remarks>
	/// Deliberately not <see cref="WorkflowReplayState.Name"/>, which throws when there is no ExecutionStarted
	/// event, precisely the DR-1/DR-2 condition the discarded branch exists to handle. That exception would escape
	/// <see cref="ProcessBatchAsync"/> and the pump would abandon the work item, so reading the name the obvious way
	/// would make the metrics change engine behaviour.
	/// </remarks>
	private static string MetricName(WorkflowReplayState state) => state.ExecutionStartedEvent?.Name ?? EngineMetrics.UNRESOLVED_NAME;

	/// <summary>The single checkpoint choke point: counts what this batch is dispatching, then commits it.</summary>
	/// <remarks>
	/// Every one of the three checkpoint sites goes through here, so the rewind branch (whose messages live in
	/// their own list, not in the outer <c>workflowMessages</c>) is counted like any other. Counting at the call
	/// sites instead would have silently reported zero dispatched messages for every rewound batch.
	/// </remarks>
	private async Task CheckpointAsync(WorkflowCheckpointRequest request)
	{
		Metrics.RecordDispatchedMessages(request.StepMessages.Count, request.TimerMessages.Count, request.WorkflowMessages.Count);
		await _checkpoint(request).ConfigureAwait(false);
	}

	private static WorkflowCheckpointRequest BuildCheckpointRequest(
		WorkflowWorkItem workItem,
		WorkflowReplayState replayState,
		IReadOnlyList<WorkflowMessage> stepMessages,
		IReadOnlyList<WorkflowMessage> timerMessages,
		IReadOnlyList<WorkflowMessage> workflowMessages,
		WorkflowNewExecution? newExecution,
		string? customStatus = null,
		ApprovalChanges? approvals = null,
		IReadOnlyList<string>? pendingEvents = null)
		=> new()
		{
			WorkItem = workItem,
			ReplayState = replayState,
			StepMessages = stepMessages,
			TimerMessages = timerMessages,
			WorkflowMessages = workflowMessages,
			NewExecution = newExecution,
			CustomStatus = customStatus,
			PendingEvents = pendingEvents,
			OpenedApprovals = approvals?.Opened ?? [],
			ClosedApprovalIds = approvals?.Closed ?? [],
		};

	private WorkflowDefinition ResolveDefinition(WorkflowReplayState state, IServiceProvider? serviceProvider)
	{
		string name = state.Name
			?? throw new InvalidOperationException("Cannot resolve a WorkflowDefinition: the replay state has no recorded ExecutionStarted event.");

		return _catalog.CreateInstance(name, state.Version, serviceProvider);
	}

	/// <summary>
	/// Applies the reconciliation drop rules to a batch of new messages against an instance's replay state,
	/// appending every surviving message's event.
	/// </summary>
	/// <remarks>
	/// A store delivers a new instance's <c>ExecutionStarted</c> message first, and the dispatcher also copes when it
	/// does not: while the state holds only the just-added marker, a batch whose first <c>ExecutionStarted</c> message is
	/// not first is read with that message moved to the front and every other message in its claimed order (see
	/// <see cref="StartFirst"/>). A message queued for the id before its instance existed can be claimed ahead of the
	/// start; DR-2 would take it for a stale response, discard the whole batch and consume the start message with it,
	/// and the instance would never start. Done this way what was claimed ahead is applied after the start. Nothing
	/// moves when the state already holds more than the marker, nor when the batch holds no <c>ExecutionStarted</c>
	/// message: that is a stale response to an instance purged since, which DR-2 still discards. The move reaches only
	/// the batch the store claimed: a start behind more messages than one claim holds is not in it. The list the work
	/// item carries is not reordered, since the callers read it as claimed.
	/// <para>
	/// DR-1/DR-2/DR-3 abandon the whole batch (return <see langword="false"/>); DR-4/DR-5 drop just the one message and
	/// continue; DR-6 marks a message consumed without appending it to history. Everything else is appended
	/// unconditionally; messages already appended earlier in the same batch are <em>not</em> rolled back when a later
	/// message triggers a <see langword="false"/> return.
	/// </para>
	/// <para>
	/// Two departures from the rules above apply while a <see cref="WorkflowStatus.Failed"/> instance is rewound, since
	/// its claim also holds whatever reached it after it failed. DR-3 does not apply, because abandoning that batch
	/// would lose the rewind with it. DR-7, an addition, consumes without appending what the new execution must not
	/// replay: a terminate, suspend or resume aimed at the execution that failed, a fired timer, which the rewind
	/// queues again, and an approval decision, since the rewind asks again. A task result or external event is
	/// appended, so the rewind carries it into the new execution.
	/// </para>
	/// <para>
	/// DR-3 does not apply to a <see cref="WorkflowStatus.Suspended"/> instance either, which is not finished: what
	/// reaches it is still waiting to be applied, so everything claimed with its rewind is appended and carried into
	/// the new execution.
	/// </para>
	/// <para>
	/// DR-5 spares one kind of mismatch: a task result addressed to an execution this one was rewound from (see
	/// <see cref="ExecutionStartedRecord.RewoundFromExecutionIds"/>), whose task is still waiting for it here.
	/// </para>
	/// <para>
	/// DR-8, applied before DR-3, consumes a request to run again from a task without appending it, whether or not it is
	/// acted on: the dispatcher reads it from the batch. While one is acted on, a rewind claimed with it is consumed the
	/// same way, and so, by DR-7, are a terminate, suspend, resume and fired timer aimed at the finished execution. An
	/// approval decision is appended, since a kept approval takes it.
	/// </para>
	/// </remarks>
	/// <param name="state">The instance's replay state, mutated in place with every surviving message's event.</param>
	/// <param name="newMessages">The batch of new messages to reconcile, in the order they were claimed. It is read, never changed.</param>
	/// <param name="revivesFailed">Whether this batch rewinds a <see cref="WorkflowStatus.Failed"/> instance.</param>
	/// <param name="isRerunning">Whether this batch runs a finished execution again from a task.</param>
	/// <returns><see langword="true"/> if the work item should be processed further; <see langword="false"/> if it should be discarded (acked with no outbound messages, not abandoned).</returns>
	/// <exception cref="InvalidOperationException">A message does not carry an instance id.</exception>
	private static bool Reconcile(WorkflowReplayState state, IList<WorkflowMessage> newMessages, bool revivesFailed, bool isRerunning)
	{
		foreach (WorkflowMessage message in StartFirst(state, newMessages))
		{
			// DR-0: a message with no instance id is a hard failure, not a drop.
			if (string.IsNullOrWhiteSpace(message.Instance.InstanceId))
			{
				throw new InvalidOperationException("A dispatched workflow message does not carry an instance id.");
			}

			// DR-1: the replayed history is corrupt (more than the just-added marker, but no ExecutionStarted).
			if (!state.IsValid)
			{
				return false;
			}

			// DR-2: nothing but the just-added marker is present and this message isn't ExecutionStarted; the
			// instance was purged/deleted and this is a stale response arriving after the fact.
			if (state.Events.Count == 1 && message.Event.EventType != WorkflowEventType.ExecutionStarted)
			{
				return false;
			}

			// DR-8: a request to run again from a task is read from the batch, never replayed; see the remarks.
			if (message.Event is ExecutionRerunRecord || (isRerunning && message.Event is ExecutionRewoundRecord))
			{
				continue;
			}

			// DR-3: a rewind arriving alongside other messages at a terminal instance; abandon the whole batch.
			// A rewind arriving ALONE at a terminal instance does not trip this (that's the intended revival path),
			// neither does one reviving a Failed instance, and a suspended instance is not terminal.
			if (!revivesFailed
				&& message.Event.EventType == WorkflowEventType.ExecutionRewound
				&& state.ExecutionStartedEvent is not null
				&& state.Status is not (WorkflowStatus.Running or WorkflowStatus.Suspended)
				&& newMessages.Count > 1)
			{
				return false;
			}

			// DR-4: a duplicate genesis event for a generation that has already recorded its ExecutionStarted.
			if (message.Event.EventType == WorkflowEventType.ExecutionStarted && state.ExecutionStartedEvent is not null)
			{
				continue;
			}

			// DR-5: a message carrying a different, non-blank execution id than the current generation: stale, unless
			// it is a task result this rewound execution is still owed.
			if (message.Event.EventType != WorkflowEventType.ExecutionStarted
				&& !string.IsNullOrWhiteSpace(message.Instance.ExecutionId)
				&& !string.Equals(message.Instance.ExecutionId, state.Instance?.ExecutionId, StringComparison.Ordinal)
				&& !IsResultForRewoundExecution(state, message))
			{
				continue;
			}

			// DR-6: a rewind self-trigger while already running has already been applied; consume without re-appending.
			if (message.Event.EventType == WorkflowEventType.ExecutionRewound && state.Status == WorkflowStatus.Running)
			{
				continue;
			}

			// DR-7: left out of what a rewind, or a run again, carries into the new execution, see the remarks.
			if ((revivesFailed || isRerunning)
				&& message.Event.EventType is WorkflowEventType.ExecutionTerminated
					or WorkflowEventType.ExecutionSuspended
					or WorkflowEventType.ExecutionResumed
					or WorkflowEventType.TimerFired)
			{
				continue;
			}

			if (revivesFailed && message.Event.EventType == WorkflowEventType.ApprovalResolved)
			{
				continue;
			}

			state.AddEvent(message.Event);
		}

		return true;
	}

	/// <summary>Returns the batch in the order to reconcile it: for a new instance, with its first <c>ExecutionStarted</c> message at the front.</summary>
	/// <remarks>
	/// The move is stable, so every other message keeps its claimed place, and it applies only while the state holds
	/// nothing but the just-added marker (the condition of DR-2). The claimed list itself is returned when nothing moves,
	/// and a copy when the start does: the work item's list is never changed. Only the first <c>ExecutionStarted</c>
	/// message moves; a later one is a duplicate genesis that DR-4 drops where it stands.
	/// </remarks>
	/// <param name="state">The instance's replay state, holding the just-added marker.</param>
	/// <param name="newMessages">The batch of new messages, in the order they were claimed.</param>
	/// <returns>The messages to reconcile, in the order to reconcile them.</returns>
	private static IEnumerable<WorkflowMessage> StartFirst(WorkflowReplayState state, IList<WorkflowMessage> newMessages)
	{
		if (state.Events.Count != 1)
		{
			return newMessages;
		}

		for (int index = 0; index < newMessages.Count; index++)
		{
			if (newMessages[index].Event.EventType != WorkflowEventType.ExecutionStarted)
			{
				continue;
			}

			// The first start of the batch: already in front, or the one to move there.
			if (index == 0)
			{
				return newMessages;
			}

			return [newMessages[index], .. newMessages.Take(index), .. newMessages.Skip(index + 1)];
		}

		return newMessages;
	}

	/// <summary>Determines whether a message answers a task of an execution the current one was rewound from.</summary>
	/// <remarks>
	/// Only task results qualify. A timer is queued again by the rewind itself, and everything else addressed to a
	/// superseded execution is meant for that execution alone. Taking a result is safe because a rewind keeps task
	/// ids and re-issues only tasks that already had their answer. An approval decision never qualifies: the rewind
	/// asks again under the same task id, and the decision was made about the request it replaced.
	/// </remarks>
	private static bool IsResultForRewoundExecution(WorkflowReplayState state, WorkflowMessage message)
		=> message.Event is StepCompletedRecord or StepFailedRecord
				or SubWorkflowCompletedRecord or SubWorkflowFailedRecord
				or EntityCallCompletedRecord or EntityCallFailedRecord
				or EntityLockGrantedRecord
			&& state.ExecutionStartedEvent?.RewoundFromExecutionIds is { } rewoundFrom
			&& rewoundFrom.Any(executionId => string.Equals(executionId, message.Instance.ExecutionId, StringComparison.Ordinal));

	/// <summary>Records a scheduled step in history and queues the matching work item for the step dispatcher.</summary>
	/// <remarks>
	/// The trace context is passed in rather than read from <see cref="Activity.Current"/>: this method is static
	/// and its dispatcher runs many batches concurrently, so there is no safe ambient value to read, and one that
	/// happens to work today would break the moment translation moved behind an <c>await</c>.
	/// </remarks>
	private static void TranslateSchedule(WorkflowReplayState state, ScheduleStepAction action, List<WorkflowMessage> stepMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;
		string? fairnessKey = string.IsNullOrEmpty(action.FairnessKey) ? state.FairnessKey : action.FairnessKey;

		// Stamped on BOTH copies below. The step dispatcher reads the message copy and replay reads the history
		// copy, so setting only one would silently desynchronize what a step parents off from what a later replay
		// records: the same duplication trap Tags already sits in.
		state.AddEvent(new StepScheduledRecord { EventId = action.Id, Name = action.Name, Version = action.Version, Input = action.Input, Tags = action.Tags, AttemptTimeout = action.AttemptTimeout, Attempt = action.Attempt, TraceParent = traceParent, TraceState = traceState, Limit = action.Limit, Priority = action.Priority, FairnessKey = fairnessKey });

		// The message carries the SAME event id as the history record, and that is the whole correlation
		// mechanism: the step dispatcher echoes this id back as the completion's TaskScheduledId, and replay
		// matches it against the scheduled event to resolve the task the workflow is awaiting. An id of -1 here,
		// the usual convention for an event that has not been appended to a history yet, makes every completion
		// unmatchable, so the workflow waits on a task nothing will ever complete and stays Running forever.
		stepMessages.Add(new WorkflowMessage
		{
			Event = new StepScheduledRecord { EventId = action.Id, Name = action.Name, Version = action.Version, Input = action.Input, Tags = action.Tags, AttemptTimeout = action.AttemptTimeout, Attempt = action.Attempt, TraceParent = traceParent, TraceState = traceState, Limit = action.Limit, Priority = action.Priority, FairnessKey = fairnessKey },
			Instance = instance,
		});
	}

	/// <summary>Records a created timer in history and queues its firing. See <see cref="TranslateSchedule"/> for why the context is a parameter.</summary>
	private static void TranslateTimer(WorkflowReplayState state, CreateTimerAction action, List<WorkflowMessage> timerMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;

		state.AddEvent(new TimerCreatedRecord { EventId = action.Id, FireAt = action.FireAt, EventName = action.EventName, IsExecutionDeadline = action.IsExecutionDeadline, RetryAttempt = action.RetryAttempt, TraceParent = traceParent, TraceState = traceState });
		timerMessages.Add(new WorkflowMessage
		{
			Event = new TimerFiredRecord { EventId = -1, TimerId = action.Id, FireAt = action.FireAt },
			Instance = instance,
		});
	}

	/// <summary>Records a sub-workflow creation in history and queues the child instance's start message.</summary>
	/// <remarks>
	/// The child's <see cref="ExecutionStartedRecord"/> built below is the <em>only</em> parent-to-child causality
	/// carrier the engine has; the parent-side history record is a <see cref="SubWorkflowCreatedRecord"/>, which
	/// carries no trace context, so leaving it unstamped would fragment every fan-out workflow into N disconnected
	/// traces. See <see cref="TranslateSchedule"/> for why the context is a parameter.
	/// </remarks>
	private static void TranslateSubWorkflow(WorkflowReplayState state, CreateSubWorkflowAction action, List<WorkflowMessage> workflowMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;
		IReadOnlyDictionary<string, string>? mergedTags = MergeTags(action.Tags, state.Tags);

		state.AddEvent(new SubWorkflowCreatedRecord
		{
			EventId = action.Id,
			Name = action.Name,
			Version = action.Version,
			InstanceId = action.InstanceId,
			Input = action.Input,
			Tags = mergedTags,
			IsHidden = action.IsHidden,
			FairnessKey = state.FairnessKey,
		});

		WorkflowInstanceId childInstance = new() { InstanceId = action.InstanceId, ExecutionId = Guid.NewGuid().ToString("N") };
		ExecutionStartedRecord startedEvent = new()
		{
			EventId = -1,
			Input = action.Input,
			Name = action.Name,
			Version = action.Version,
			Instance = childInstance,
			Parent = new ParentWorkflowInfo { Name = state.Name, Version = state.Version, TaskScheduleId = action.Id, Instance = instance },
			Tags = mergedTags,
			TraceParent = traceParent,
			TraceState = traceState,
			IsHidden = action.IsHidden,
			FairnessKey = state.FairnessKey,
		};
		workflowMessages.Add(new WorkflowMessage { Event = startedEvent, Instance = childInstance });
	}

	/// <summary>Records an outgoing external event in history and queues it for the instance it targets.</summary>
	/// <remarks>
	/// The sending side's history record is an <see cref="EventSentRecord"/>, which carries no trace context by
	/// design: the receiving turn links back to this one rather than the other way round. See
	/// <see cref="TranslateSchedule"/> for why the context is a parameter.
	/// </remarks>
	private static void TranslateSendEvent(WorkflowReplayState state, SendEventAction action, List<WorkflowMessage> workflowMessages, string? traceParent, string? traceState)
	{
		state.AddEvent(new EventSentRecord { EventId = action.Id, InstanceId = action.InstanceId, Name = action.EventName, Input = action.EventData });
		workflowMessages.Add(new WorkflowMessage
		{
			Event = new EventRaisedRecord { EventId = -1, Name = action.EventName, Input = action.EventData, DeliverAt = action.DeliverAt, TraceParent = traceParent, TraceState = traceState },
			Instance = new WorkflowInstanceId { InstanceId = action.InstanceId },
		});
	}

	/// <summary>Records a pinned <c>GetVersion</c> value in history. History-only; unlike every other action here, nothing is sent anywhere.</summary>
	/// <remarks>The record says the call took a task id, so that every later replay takes it again.</remarks>
	private static void TranslateRecordVersion(WorkflowReplayState state, RecordVersionAction action)
		=> state.AddEvent(new VersionRecordedRecord { EventId = action.Id, VersionKey = action.VersionKey, Value = action.Value, ConsumesTaskId = true });
}
