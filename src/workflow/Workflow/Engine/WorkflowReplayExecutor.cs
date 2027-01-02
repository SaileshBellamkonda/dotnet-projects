// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Replays a workflow instance's history against its <see cref="WorkflowDefinition"/> and produces the
/// actions its current turn requests.
/// </summary>
/// <remarks>
/// Independently named — the DurableTask.Core equivalent is <c>DurableTask.Core.TaskOrchestrationExecutor</c>.
/// One instance replays exactly one turn — construct a fresh executor per work item; extended-session cursor reuse
/// (the <c>ExecuteNewEvents</c> of DurableTask.Core) is not implemented, since the dispatcher owns session/scope lifetime and would be the only consumer that
/// needs it. Initializes a new instance with the given replay state,
/// workflow definition, and optional serializer/carryover behavior.
/// </remarks>
/// <param name="replayState">The instance's accumulated replay state — its <see cref="WorkflowReplayState.Instance"/> must already be set.</param>
/// <param name="definition">The workflow definition to execute.</param>
/// <param name="payloadSerializer">The serializer used for step/sub-workflow/event payloads. Defaults to <see cref="JsonPayloadSerializer.Default"/>.</param>
/// <param name="carryOverExternalEvents">Whether external events raised while a continue-as-new is pending should be carried over into the next execution generation, rather than delivered immediately. Defaults to <see langword="true"/>.</param>
/// <exception cref="ArgumentNullException"><paramref name="replayState"/> or <paramref name="definition"/> is <see langword="null"/>.</exception>
/// <exception cref="InvalidOperationException"><paramref name="replayState"/> has no recorded <see cref="WorkflowReplayState.Instance"/>.</exception>
public sealed class WorkflowReplayExecutor(
	WorkflowReplayState replayState,
	WorkflowDefinition definition,
	IPayloadSerializer? payloadSerializer = null,
	bool carryOverExternalEvents = true)
{
	private readonly WorkflowReplayState _replayState = replayState ?? throw new ArgumentNullException(nameof(replayState));
	private readonly WorkflowDefinition _definition = definition ?? throw new ArgumentNullException(nameof(definition));
	private readonly bool _carryOverExternalEvents = carryOverExternalEvents;
	private readonly InlineTaskScheduler _scheduler = new();

	// GetVersion must return synchronously at the call site -- the body branches on it immediately and cannot
	// suspend to "catch up" with a future history event -- so every version this execution has ever pinned must
	// be known before the context (and therefore the body) exists. Computed directly in the context's own field
	// initializer, from the primary constructor's replayState parameter: a field initializer cannot reference
	// another instance field (CS0236), only static members and constructor parameters.
	private readonly ReplayWorkflowRunContext _context = new(
		RequireInstance(replayState),
		payloadSerializer ?? JsonPayloadSerializer.Default,
		PreScanPinnedVersions(replayState),
		PreScanVersionKeysOwedTaskId(replayState),
		PreScanTimerIdsRecordedOnce(replayState),
		replayState.ExecutionStartedEvent?.GuidSeed,
		PreScanGlobalResults(replayState),
		replayState.Events.Where(RewindFailureAnalysis.IsRecordedWork).Select(static recorded => recorded.EventId));

	private Task<string?>? _bodyResult;
	private bool _diverged;

	/// <summary>Gets what this replay reports to, or <see langword="null"/> to report nothing.</summary>
	internal ReplayTrace? Trace { get; init; }

	/// <summary>Gets whether the body is running something it already ran in an earlier turn.</summary>
	internal bool IsReplaying => _context.IsReplaying;

	/// <summary>Gets the names of the events the body is still waiting to receive, once <see cref="Execute"/> has run.</summary>
	internal IReadOnlyList<string> PendingEventNames => _context.PendingEventNames;

	/// <summary>Gets the global step results this turn computed, once <see cref="Execute"/> has run; none when the replay disagreed with history.</summary>
	internal IReadOnlyList<GlobalStepResult> NewGlobalResults => _diverged ? [] : _context.NewGlobalResults;

	/// <summary>Replays this instance's past and new history, driving its workflow body and collecting the resulting actions.</summary>
	/// <returns>The actions this turn produced that are genuinely new — not already reflected by a matching historical event.</returns>
	public IReadOnlyList<WorkflowAction> Execute()
	{
		SynchronizationContext? previousContext = SynchronizationContext.Current;

		try
		{
			SynchronizationContext.SetSynchronizationContext(new ReplaySynchronizationContext(_scheduler));
			Trace?.Replayed = true;

			try
			{
				ProcessEvents(_replayState.PastEvents, isReplaying: true);
				ProcessEvents(_replayState.NewEvents, isReplaying: false);

				// Also after the last event: abandoning receives cancels tokens outside any event.
				_context.ThrowIfGlobalStepMismatch();

				if (_bodyResult is { IsCompleted: true } completedResult)
				{
					// The body is done, so nothing it does from here on could possibly still be awaiting a
					// ReceiveEvent call -- clear any still-outstanding one (the losing side of an author-level
					// WhenAny, most commonly) so its internal timeout timer, if any, cannot keep HasOpenTasks true
					// and block this execution from ever checkpointing as complete.
					_context.AbandonOutstandingReceives();

					if (!_context.HasOpenTasks)
					{
						if (completedResult.IsFaulted)
						{
							Exception exception = completedResult.Exception!.InnerExceptions.FirstOrDefault() ?? completedResult.Exception!;

							// A body that ends canceled -- an unobserved canceled timer/step, or its own token firing --
							// is failed here, not propagated out of Execute(): propagating would abandon the work item
							// for retry, and nothing about a canceled body resolves itself on a later attempt. Failed is
							// rewindable; an endless abandon/retry loop is not.
							_context.FailWorkflow(exception is OperationCanceledException ? new TaskCanceledException(completedResult) : exception);
						}
						else if (completedResult.IsCanceled)
						{
							_context.FailWorkflow(new TaskCanceledException(completedResult));
						}
						else
						{
							_context.CompleteWorkflow(completedResult.Result);
						}
					}
				}
			}
			catch (NonDeterministicWorkflowException exception)
			{
				// Must never escape Execute(): a mismatch here is checkpointed as a Failed completion, not thrown
				// back to the dispatcher — otherwise the dispatcher would abandon the work item instead.
				Trace?.Diverged = true;
				_diverged = true;
				_context.FailWorkflow(exception);
			}

			return _context.PendingActions;
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previousContext);
		}
	}

	private static WorkflowInstanceId RequireInstance(WorkflowReplayState replayState)
		=> replayState.Instance
			?? throw new InvalidOperationException("Cannot execute a workflow whose ExecutionStarted event has no recorded instance identity.");

	/// <summary>
	/// Scans every event of the replay state for the versions already pinned for this execution, before the body ever
	/// runs.
	/// </summary>
	/// <remarks>
	/// <see cref="WorkflowReplayState.NewEvents"/> are scanned too: the first turn of a generation that continued as
	/// new with carried versions holds their records there, since nothing of it is persisted yet. No other new event
	/// is a version record, because one this turn pins is appended only after the body has run. A later record for the
	/// same key wins.
	/// </remarks>
	private static Dictionary<string, string> PreScanPinnedVersions(WorkflowReplayState replayState)
	{
		Dictionary<string, string> pinned = new(StringComparer.Ordinal);
		foreach (VersionRecordedRecord record in replayState.Events.OfType<VersionRecordedRecord>())
		{
			pinned[record.VersionKey] = record.Value;
		}

		return pinned;
	}

	/// <summary>Collects the global step results of every turn record, before the body ever runs.</summary>
	/// <remarks>
	/// Every turn's, not only those of turns already replayed: a result computed late lies on the record of the turn
	/// that computed it, which follows the point in history where the workflow makes the call.
	/// </remarks>
	private static Dictionary<int, GlobalStepResult> PreScanGlobalResults(WorkflowReplayState replayState)
	{
		Dictionary<int, GlobalStepResult> results = [];
		foreach (TurnStartedRecord turn in replayState.Events.OfType<TurnStartedRecord>())
		{
			foreach (GlobalStepResult result in turn.GlobalResults ?? [])
			{
				results[result.TaskId] = result;
			}
		}

		return results;
	}

	/// <summary>
	/// Scans <see cref="WorkflowReplayState.PastEvents"/> for the version keys whose pinning call took a task id, which
	/// this replay therefore has to take again.
	/// </summary>
	/// <remarks>
	/// The id is owed when the record says the call took it (<see cref="VersionRecordedRecord.ConsumesTaskId"/>). A
	/// record that does not say so was either carried across a continue-as-new, which took no id, or persisted before
	/// the property existed, when replays skipped the id: the turn that recorded it is then the only witness, and the
	/// id is owed only if that turn scheduled something after it, above the id.
	/// <para>
	/// Either way the id is not owed once a scheduled record carries it. Such a history moved on without it -- a
	/// replay that skips the id ran a later turn -- and taking it now would shift everything recorded since.
	/// </para>
	/// </remarks>
	private static HashSet<string> PreScanVersionKeysOwedTaskId(WorkflowReplayState replayState)
	{
		// The records whose call took a task id, and the unmarked ones of the turn being scanned.
		List<VersionRecordedRecord> tookTaskId = [];
		List<VersionRecordedRecord> recordedThisTurn = [];
		HashSet<int> scheduledTaskIds = [];

		foreach (WorkflowEvent workflowEvent in replayState.PastEvents)
		{
			switch (workflowEvent)
			{
				case TurnStartedRecord:
					recordedThisTurn.Clear();
					break;

				case VersionRecordedRecord { ConsumesTaskId: true } record:
					tookTaskId.Add(record);
					break;

				// A negative event id marks a record carried across a continue-as-new.
				case VersionRecordedRecord { EventId: >= 0 } record:
					recordedThisTurn.Add(record);
					break;

				// Every record a replay matches against a pending action by task id.
				case StepScheduledRecord or TimerCreatedRecord or SubWorkflowCreatedRecord or EventSentRecord
					or EntityCallScheduledRecord or EntityLockRequestedRecord or EntityLockReleasedRecord
					or ApprovalRequestedRecord or ApprovalCanceledRecord:
					scheduledTaskIds.Add(workflowEvent.EventId);
					tookTaskId.AddRange(recordedThisTurn);
					recordedThisTurn.Clear();
					break;
			}
		}

		return tookTaskId
			.Where(record => !scheduledTaskIds.Contains(record.EventId))
			.Select(record => record.VersionKey)
			.ToHashSet(StringComparer.Ordinal);
	}

	/// <summary>Scans <see cref="WorkflowReplayState.PastEvents"/> for the task ids history records exactly one timer under.</summary>
	/// <remarks>
	/// Known only after the whole history has been read, which is why the context cannot work it out as it replays. See
	/// <see cref="ReplayWorkflowRunContext.HandleTimerCreatedEvent"/> for what it decides.
	/// </remarks>
	private static HashSet<int> PreScanTimerIdsRecordedOnce(WorkflowReplayState replayState)
	{
		HashSet<int> seen = [];
		HashSet<int> recordedOnce = [];
		foreach (TimerCreatedRecord timer in replayState.PastEvents.OfType<TimerCreatedRecord>())
		{
			if (seen.Add(timer.EventId))
			{
				recordedOnce.Add(timer.EventId);
			}
			else
			{
				recordedOnce.Remove(timer.EventId);
			}
		}

		return recordedOnce;
	}

	private void ProcessEvents(IReadOnlyList<WorkflowEvent> events, bool isReplaying)
	{
		_context.SetIsReplaying(isReplaying);

		foreach (WorkflowEvent workflowEvent in events)
		{
			ProcessEvent(workflowEvent);
		}
	}

	private void ProcessEvent(WorkflowEvent workflowEvent)
	{
		if (workflowEvent.EventType == WorkflowEventType.TurnStarted)
		{
			_context.SetCurrentUtcDateTime(workflowEvent.Timestamp);
			return;
		}

		bool overridesSuspension = workflowEvent.EventType is WorkflowEventType.ExecutionResumed or WorkflowEventType.ExecutionTerminated;
		if (_context.IsSuspended && !overridesSuspension)
		{
			_context.HandleEventWhileSuspended(workflowEvent);
			return;
		}

		int firstTaskId = _context.NextTaskId;
		switch (workflowEvent)
		{
			case ExecutionStartedRecord started:
				_context.SetFairnessKey(started.FairnessKey);
				if (started.Deadline is { } deadline)
				{
					// Safe to call on every replay of this record, not just the first: HandleTimerCreatedEvent
					// reconciles the redundant CreateTimerAction this produces on turn 2+ against the already-
					// persisted turn-1 TimerCreatedRecord exactly like any other repeated action, and it refreshes
					// _deadlineTimerId as it does -- so a genuine later SetDeadline call, which appears later in
					// PastEvents, is replayed after this one and correctly wins.
					_context.SetDeadline(deadline);
				}

				_bodyResult = _definition.Execute(_context, started.Input);
				break;
			case ExecutionTerminatedRecord terminated:
				_context.HandleExecutionTerminatedEvent(terminated);
				break;
			case StepScheduledRecord scheduled:
				_context.HandleStepScheduledEvent(scheduled);
				break;
			case StepCompletedRecord completed:
				_context.HandleStepCompletedEvent(completed);
				break;
			case StepFailedRecord failed:
				_context.HandleStepFailedEvent(failed);
				break;
			case SubWorkflowCreatedRecord subCreated:
				_context.HandleSubWorkflowCreatedEvent(subCreated);
				break;
			case SubWorkflowCompletedRecord subCompleted:
				_context.HandleSubWorkflowCompletedEvent(subCompleted);
				break;
			case SubWorkflowFailedRecord subFailed:
				_context.HandleSubWorkflowFailedEvent(subFailed);
				break;
			case TimerCreatedRecord timerCreated:
				_context.HandleTimerCreatedEvent(timerCreated);
				break;
			case TimerFiredRecord timerFired:
				_context.HandleTimerFiredEvent(timerFired);
				break;
			case ApprovalRequestedRecord approvalRequested:
				_context.HandleApprovalRequestedEvent(approvalRequested);
				break;
			case ApprovalResolvedRecord approvalResolved:
				_context.HandleApprovalResolvedEvent(approvalResolved);
				break;
			case ApprovalCanceledRecord approvalCanceled:
				_context.HandleApprovalCanceledEvent(approvalCanceled);
				break;
			case EventSentRecord eventSent:
				_context.HandleEventSentEvent(eventSent);
				break;
			case EventRaisedRecord eventRaised:
				_context.HandleEventRaisedEvent(eventRaised, !_carryOverExternalEvents, _definition);
				break;
			case EntityCallScheduledRecord entityCallScheduled:
				_context.HandleEntityCallScheduledEvent(entityCallScheduled);
				break;
			case EntityCallCompletedRecord entityCallCompleted:
				_context.HandleEntityCallCompletedEvent(entityCallCompleted);
				break;
			case EntityCallFailedRecord entityCallFailed:
				_context.HandleEntityCallFailedEvent(entityCallFailed);
				break;
			case EntityLockRequestedRecord lockRequested:
				_context.HandleEntityLockRequestedEvent(lockRequested);
				break;
			case EntityLockGrantedRecord lockGranted:
				_context.HandleEntityLockGrantedEvent(lockGranted);
				break;
			case EntityLockReleasedRecord lockReleased:
				_context.HandleEntityLockReleasedEvent(lockReleased);
				break;
			case ExecutionSuspendedRecord suspended:
				_context.HandleExecutionSuspendedEvent(suspended);
				break;
			case ExecutionResumedRecord resumed:
				_context.HandleExecutionResumedEvent(resumed, ProcessEvent);
				break;
			case ExecutionRewoundRecord or ExecutionRerunRecord:
				_context.RestartRetryBudgets();
				break;

			// Inert during replay, deliberately and exhaustively listed. A terminal record describes an outcome
			// the body already produced; a marker delimits a turn. Listing them is what lets the default arm
			// below be a hard failure.
			// ContinueAsNewRecord derives from ExecutionCompletedRecord and is matched by it.
			// VersionRecordedRecord's meaning was already consumed by the two pre-scans, before the body ever
			// ran -- there is nothing left for this pass to do with it.
			case ExecutionCompletedRecord:
			case TurnCompletedRecord:
			case VersionRecordedRecord:
				break;

			default:
				// A record type with no case would otherwise be marked played and silently discarded, losing
				// whatever it meant — the worst outcome available, because replay would then diverge from the
				// history that recorded it with nothing to show for it. This is unreachable in a correctly
				// deployed system: a record type the running binary does not know fails earlier, in the
				// converter. It is reachable in exactly one situation, which is the one worth failing on — a
				// record type added to the model and to the converter, but not wired in here.
				throw new InvalidOperationException(
					$"The workflow replay executor has no case for history event '{workflowEvent.EventType}' ({workflowEvent.GetType().Name}). "
					+ "A new history record must be handled here, or added to the inert list above if it genuinely has no replay behaviour.");
		}

		if (Trace is { } trace)
		{
			// The events held while suspended are applied from inside the resume, and have claimed their ids by now.
			for (int taskId = firstTaskId; taskId < _context.NextTaskId; taskId++)
			{
				trace.TaskCauses.TryAdd(taskId, workflowEvent);
			}
		}

		workflowEvent.IsPlayed = true;

		// Right after the event whose code recorded it, before anything else is replayed.
		_context.ThrowIfGlobalStepMismatch();
	}

	/// <summary>
	/// A <see cref="SynchronizationContext"/> that posts/sends every continuation onto <see cref="InlineTaskScheduler"/>.
	/// </summary>
	/// <remarks>
	/// Determinism-critical: this is what makes a workflow body's <c>await</c> continuations
	/// resume synchronously, inline, on the thread driving <see cref="Execute"/> — never on the .NET thread pool.
	/// Ported semantically from the identically-shaped <c>TaskOrchestrationSynchronizationContext</c> of DurableTask.Core.
	/// No <c>ConfigureAwait</c> anywhere in this replay path is deliberate, not an oversight: detaching a
	/// continuation from this <see cref="SynchronizationContext"/> would break the single-threaded, in-order
	/// resumption this class exists to guarantee.
	/// </remarks>
	private sealed class ReplaySynchronizationContext(TaskScheduler scheduler) : SynchronizationContext
	{
		public override void Post(SendOrPostCallback d, object? state)
			=> Task.Factory.StartNew(() => d(state), CancellationToken.None, TaskCreationOptions.None, scheduler);

		public override void Send(SendOrPostCallback d, object? state)
		{
			Task task = new(() => d(state));
			task.RunSynchronously(scheduler);
			task.Wait();
		}
	}
}
