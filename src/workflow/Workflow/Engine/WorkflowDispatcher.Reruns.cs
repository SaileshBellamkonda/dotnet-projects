// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcher
{
	/// <summary>Determines whether an execution is one that can be run again from a task now.</summary>
	/// <remarks>A completed or terminated execution, or a failed one with no rewind claimed in the same batch.</remarks>
	private static bool CanRunAgain(WorkflowReplayState state, bool rewindClaimed)
		=> state.ExecutionStartedEvent is not null
			&& (state.Status is WorkflowStatus.Completed or WorkflowStatus.Terminated || (state.Status == WorkflowStatus.Failed && !rewindClaimed));

	/// <summary>Runs a finished execution again from one of its tasks in a new execution, or refuses and leaves it as it was.</summary>
	/// <remarks>
	/// The new execution's first turn runs here, so that nothing is committed unless the registered workflow replays the
	/// kept history. A refusal is only logged: the request was queued, so there is no caller to answer. A finished
	/// execution is never failed again, so a request that keeps failing to process is given up rather than poisoned.
	/// </remarks>
	private async Task RerunAsync(WorkflowWorkItem workItem, WorkflowReplayState state, ExecutionRerunRecord request, IServiceProvider? serviceProvider, long batchStartedAt, CancellationToken cancellationToken)
	{
		string metricName = MetricName(state);
		RerunTurn turn;
		try
		{
			turn = await PrepareRerunAsync(workItem, state, request, serviceProvider).ConfigureAwait(false);
		}
		catch (Exception exception) when (!exception.IsFatal() && exception is not OperationCanceledException && ShouldPoisonAfterFailure(exception, workItem.DequeueCount))
		{
			turn = RerunTurn.Refused(WorkflowRerunRefusal.ProcessingFailed, exception.Message);
		}

		cancellationToken.ThrowIfCancellationRequested();
		if (turn.Refusal is { } refusal)
		{
			Metrics.RecordTurn(metricName, EngineMetrics.TURN_DISCARDED, TimeProvider.GetElapsedTime(batchStartedAt));
			EngineLog.WorkflowRerunRefused(Logger, _name, metricName, workItem.InstanceId, request.FromSequenceNumber, refusal, turn.Detail);

			// The execution is left as it was. Its history and state are written only if the batch claimed something else
			// that has to be kept; the request alone is just consumed.
			WorkflowReplayState kept = state.NewEvents.Any(static recorded => recorded is not TurnStartedRecord) ? state : new WorkflowReplayState();
			await CheckpointAsync(BuildCheckpointRequest(workItem, kept, [], [], [], newExecution: null)).ConfigureAwait(false);
			return;
		}

		Metrics.RecordTurn(metricName, EngineMetrics.TURN_RERUN, TimeProvider.GetElapsedTime(batchStartedAt));
		EngineLog.WorkflowRerun(Logger, _name, metricName, request.FromSequenceNumber);
		await CheckpointAsync(BuildCheckpointRequest(workItem, state, turn.StepMessages, turn.TimerMessages, turn.WorkflowMessages, turn.NewExecution, turn.CustomStatus, turn.Approvals, turn.PendingEvents)).ConfigureAwait(false);
		turn.Logs?.Flush(LogWriter!, workItem.InstanceId, workItem.ExecutionId, turn.NewExecution?.NewExecutionId);
	}

	/// <summary>Builds the new execution a run again from a task starts with, and runs its first turn.</summary>
	/// <remarks>
	/// What to keep is <see cref="WorkflowRerunPlanner"/>'s decision. The new history is the kept part of the old one,
	/// then a turn made of the request's record and what the kept tasks and the workflow are still owed; replaying it
	/// asks for the removed tasks again at the points the body first asked for them, and they are recorded now. Pending
	/// timers are set again for the time they had left when the picked task was asked for, except the execution
	/// deadline, which keeps its instant. Unlike a rewind, the new execution names no earlier one as a source of task
	/// results: task ids are used again, and a late result must not answer the new task.
	/// </remarks>
	private async Task<RerunTurn> PrepareRerunAsync(WorkflowWorkItem workItem, WorkflowReplayState state, ExecutionRerunRecord request, IServiceProvider? serviceProvider)
	{
		if (!string.Equals(request.ExpectedExecutionId, state.Instance!.ExecutionId, StringComparison.Ordinal))
		{
			return RerunTurn.Refused(WorkflowRerunRefusal.StaleExecution, $"The request was made for execution '{request.ExpectedExecutionId}', which is no longer the current one.");
		}

		DateTime now = TurnTime(state);
		WorkflowRerunPlan plan = WorkflowRerunPlanner.Plan(state.PastEvents, [.. state.NewEvents.Where(static arrived => arrived is not TurnStartedRecord)], request.FromSequenceNumber, now);
		if (plan.Refusal is { } refusal)
		{
			return RerunTurn.Refused(refusal, plan.RefusalReason!);
		}

		string newExecutionId = Guid.NewGuid().ToString("N");
		WorkflowReplayState next = new(plan.KeptHistory.Select(recorded => recorded is ExecutionStartedRecord started ? CloneStartedForRerun(started, newExecutionId, request) : recorded));
		next.AddEvent(new TurnStartedRecord { EventId = -1, Timestamp = now });
		next.AddEvent(request);
		foreach (WorkflowEvent input in plan.Inputs)
		{
			next.AddEvent(input);
		}

		string metricName = MetricName(next);
		WorkflowDefinition definition = ResolveDefinition(next, serviceProvider);

		using Activity? activity = EngineTracing.StartRooted(
			ActivitySource,
			EngineTracing.SpanName(EngineTracing.WORKFLOW_SPAN, metricName),
			ActivityKind.Server,
			EngineTracing.ParseContext(request.TraceParent, request.TraceState));

		activity?.SetTag(EngineMetrics.WORKFLOW_NAME_TAG, metricName);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, workItem.InstanceId);
		activity?.SetTag(EngineTracing.EXECUTION_ID_ATTRIBUTE, newExecutionId);
		activity?.SetTag(EngineMetrics.OUTCOME_TAG, EngineMetrics.TURN_RERUN);
		(string? traceParent, string? traceState) = EngineTracing.Capture(activity);

		// Kept only if the run again is accepted: a refused one never happened.
		WorkflowTurnLogBuffer? turnLogs = BuildTurnLogs();
		(IReadOnlyList<WorkflowAction> actions, IReadOnlyList<string>? pendingEvents, IReadOnlyList<GlobalStepResult> globalResults) = await RunBodyAsync(workItem, next, definition, serviceProvider, logSink: turnLogs?.SinkFor(isNewExecution: true)).ConfigureAwait(false);

		if (actions.OfType<CompleteWorkflowAction>().FirstOrDefault() is { } completion)
		{
			return RerunTurn.Refused(WorkflowRerunRefusal.NotReplayable, completion.FailureDetails?.ErrorMessage ?? "Replaying the kept history ended the workflow.");
		}

		WorkflowEvent picked = plan.Picked!;
		if (!actions.Any(action => action.Id == picked.EventId && IsSameTask(action, picked)))
		{
			return RerunTurn.Refused(WorkflowRerunRefusal.NotReplayable, "Replaying the kept history did not ask for the picked task again.");
		}

		if (!SupportsApprovals && FindApprovalToOpen(actions) is not null)
		{
			return RerunTurn.Refused(WorkflowRerunRefusal.ApprovalsUnsupported, $"The workflow store keeps no approvals: it does not implement {nameof(IWorkflowApprovalStore)}.");
		}

		RecordGlobalResults(next, globalResults, metricName);

		RerunTurn turn = new() { CustomStatus = ReadCustomStatus(definition, metricName), PendingEvents = pendingEvents, Logs = turnLogs };
		foreach (WorkflowAction action in actions)
		{
			TranslatePendingWork(next, action, turn.StepMessages, turn.TimerMessages, turn.WorkflowMessages, turn.Approvals, traceParent, traceState);
		}

		WorkflowInstanceId instance = next.Instance!;
		turn.TimerMessages.AddRange(plan.PendingTimers.Select(timer => new WorkflowMessage
		{
			Event = new TimerFiredRecord
			{
				EventId = -1,
				TimerId = timer.EventId,
				FireAt = timer.IsExecutionDeadline ? timer.FireAt : ExpiryOf(now, timer.FireAt > plan.PickedTurnTime ? timer.FireAt - plan.PickedTurnTime : TimeSpan.Zero),
			},
			Instance = instance,
		}));

		// A lock taken only after the kept history is held by this instance and nothing would release it. One asked for
		// again by this very turn is left alone: the entity takes it again for the same holder.
		HashSet<string> lockedAgain = actions.OfType<LockEntitiesAction>().SelectMany(static action => action.InstanceIds).ToHashSet(StringComparer.Ordinal);
		turn.WorkflowMessages.AddRange(plan.LocksToRelease.Where(entity => !lockedAgain.Contains(entity)).Select(entity => new WorkflowMessage
		{
			Event = new EntityLockReleasedRecord { EventId = -1, LockedBy = instance.InstanceId },
			Instance = new WorkflowInstanceId { InstanceId = entity },
		}));

		WorkflowReplayState seedState = new();
		foreach (WorkflowEvent recorded in next.Events)
		{
			seedState.AddEvent(recorded);
		}

		turn.NewExecution = new WorkflowNewExecution { NewExecutionId = newExecutionId, SeedState = seedState, Reason = WorkflowNewExecutionReason.Rerun };
		return turn;
	}

	/// <summary>Determines whether an action asks for the same thing a task record did.</summary>
	private static bool IsSameTask(WorkflowAction action, WorkflowEvent recorded)
		=> (action, recorded) switch
		{
			(ScheduleStepAction step, StepScheduledRecord scheduled) => string.Equals(step.Name, scheduled.Name, StringComparison.OrdinalIgnoreCase),
			(CreateSubWorkflowAction sub, SubWorkflowCreatedRecord created) => string.Equals(sub.Name, created.Name, StringComparison.OrdinalIgnoreCase),
			(CallEntityAction call, EntityCallScheduledRecord scheduled) => string.Equals(call.OperationName, scheduled.Name, StringComparison.OrdinalIgnoreCase),
			(RequestApprovalAction approval, ApprovalRequestedRecord requested) => string.Equals(approval.GroupName, requested.GroupName, StringComparison.Ordinal),
			_ => false,
		};

	/// <summary>Decides whether a failure that escaped the generation loop should fail the workflow outright rather than let the pump retry it again.</summary>
	/// <remarks>
	/// Only once <see cref="MaxDeliveryAttempts"/> is exhausted, and only for a failure that is not itself evidence
	/// of a struggling store — a lost lease means another worker already owns the work, and a configuration or
	/// transient store exception will not be fixed by failing the workflow, only by fixing the store. Everything
	/// else escaping here is an infrastructure failure (a middleware component, catalog resolution, or the
	/// checkpoint write itself), never the workflow body — see <see cref="WorkflowReplayExecutor.Execute"/>, which
	/// already turns a throwing body into a normal <see cref="WorkflowStatus.Failed"/> completion rather than an
	/// exception.
	/// </remarks>
	private bool ShouldPoisonAfterFailure(Exception exception, int dequeueCount)
		=> MaxDeliveryAttempts > 0
			&& dequeueCount >= MaxDeliveryAttempts
			&& exception is not LeaseLostException and not TransientWorkflowStoreException and not WorkflowStoreConfigurationException;

	/// <summary>Fails a workflow outright after it exceeded <see cref="MaxDeliveryAttempts"/>, instead of retrying it again.</summary>
	/// <param name="workItem">The work item being poisoned.</param>
	/// <param name="state">
	/// The original execution's replay state — always <c>originalReplayState</c> from <see cref="ProcessBatchAsync"/>,
	/// never a later continue-as-new generation's seed state, so the checkpoint this produces always addresses the
	/// same execution <paramref name="workItem"/> itself names. A crash on a later generation within the same
	/// dispatched batch is therefore recorded against the generation that received the batch, not the one that
	/// actually crashed — a known, accepted imprecision for a rare edge case, not a correctness gap in the common
	/// case (every claim without a mid-batch continue-as-new).
	/// </param>
	/// <param name="cause">The exception that kept recurring.</param>
	/// <remarks>
	/// Mirrors <see cref="TranslateRunawayChainFailure"/>'s shape: append an <see cref="ExecutionCompletedRecord"/>
	/// with <see cref="WorkflowStatus.Failed"/>, notify a waiting parent, and checkpoint through the same
	/// <see cref="BuildCheckpointRequest"/> path every other batch uses — which is also what makes every claimed
	/// message get consumed automatically, the same way any other checkpoint consumes them. The instance stays
	/// rewindable: this is an ordinary terminal completion, not a purge.
	/// </remarks>
	private async Task PoisonAsync(WorkflowWorkItem workItem, WorkflowReplayState state, Exception cause)
	{
		if (state.ExecutionStartedEvent is null)
		{
			// No ExecutionStarted was ever folded into this execution's history. The only way that can still be
			// true here is an instance whose every previous claim crashed before Reconcile ever ran — Name is
			// unresolvable without a real start event, so this is a placeholder, not a guess.
			state.AddEvent(new ExecutionStartedRecord
			{
				EventId = -1,
				Name = EngineMetrics.UNRESOLVED_NAME,
				Instance = new WorkflowInstanceId { InstanceId = workItem.InstanceId, ExecutionId = workItem.ExecutionId },
				Timestamp = TimeProvider.GetUtcNow().UtcDateTime,
			});
		}

		string metricName = MetricName(state);
		Dictionary<string, string> properties = new(StringComparer.Ordinal)
		{
			["attempts"] = workItem.DequeueCount.ToString(CultureInfo.InvariantCulture),
			["droppedMessages"] = workItem.ConsumedMessageIds.Count.ToString(CultureInfo.InvariantCulture),
		};

		PoisonedWorkItemException poisonException = new(
			$"Workflow '{metricName}' exceeded its maximum of {MaxDeliveryAttempts} delivery attempts and was failed outright rather than retried again.");

		FailureDetails failureDetails = new(
			errorType: poisonException.GetType().FullName!,
			errorMessage: poisonException.Message,
			innerFailure: FailureDetails.FromException(cause),
			isNonRetriable: true,
			properties: properties);

		List<WorkflowMessage> workflowMessages = [];
		state.AddEvent(new ExecutionCompletedRecord { EventId = -1, Result = null, Status = WorkflowStatus.Failed, FailureDetails = failureDetails });
		NotifyParentIfNeeded(state, WorkflowStatus.Failed, null, failureDetails, workflowMessages);

		Metrics.WorkItemPoisoned(_name);
		EngineLog.WorkflowPoisoned(Logger, _name, metricName, workItem.InstanceId, workItem.DequeueCount);

		ApprovalChanges approvals = new();
		CloseApprovals(state, approvals);

		await CheckpointAsync(BuildCheckpointRequest(workItem, state, [], [], workflowMessages, newExecution: null, approvals: approvals)).ConfigureAwait(false);
	}

	/// <summary>Collects a link for every new message this batch delivered that carries — or can be traced back to — its own trace context.</summary>
	/// <param name="state">The replay state whose history resolves a firing timer's own trace context.</param>
	/// <param name="newMessages">The batch's new messages.</param>
	/// <returns>The links, or <see langword="null"/> if no delivered event carried a context.</returns>
	/// <remarks>
	/// Links rather than parents, deliberately: a workflow that raises an event into another instance does not wait
	/// for it, so the two turns are causally related but not nested. This is also what makes
	/// <see cref="EventRaisedRecord.TraceParent"/> a field something actually reads — persisting a value nothing
	/// consumes would be wire weight on every history row for nothing.
	/// <para>
	/// A <see cref="TimerFiredRecord"/> carries no trace context of its own; it names the
	/// <see cref="TimerCreatedRecord"/> it corresponds to via <see cref="TimerFiredRecord.TimerId"/>, so its link is
	/// resolved by looking that record back up in <paramref name="state"/>'s history instead.
	/// </para>
	/// </remarks>
	private static List<ActivityLink>? CollectEventLinks(WorkflowReplayState state, IList<WorkflowMessage> newMessages)
	{
		List<ActivityLink>? links = null;
		foreach (WorkflowMessage message in newMessages)
		{
			ActivityContext context = message.Event switch
			{
				EventRaisedRecord { TraceParent: not null } raised => EngineTracing.ParseContext(raised.TraceParent, raised.TraceState),
				TimerFiredRecord fired => FindTimerTraceContext(state, fired.TimerId),
				_ => default,
			};

			if (context != default)
			{
				links ??= [];
				links.Add(new ActivityLink(context));
			}
		}

		return links;
	}

	private static ActivityContext FindTimerTraceContext(WorkflowReplayState state, int timerId)
	{
		TimerCreatedRecord? created = state.PastEvents.OfType<TimerCreatedRecord>().FirstOrDefault(t => t.EventId == timerId)
			?? state.NewEvents.OfType<TimerCreatedRecord>().FirstOrDefault(t => t.EventId == timerId);

		return created?.TraceParent is null ? default : EngineTracing.ParseContext(created.TraceParent, created.TraceState);
	}
}
