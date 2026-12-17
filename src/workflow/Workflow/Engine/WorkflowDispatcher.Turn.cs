// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcher
{
	/// <summary>Renews, processes and checkpoints one claimed batch, cancelling it early on a lost lease or a pump abort.</summary>
	/// <param name="workItem">The claimed batch to process.</param>
	/// <param name="abortToken">Cancelled on a forced <see cref="StopAsync"/> or a graceful one that outran <see cref="GracefulStopTimeout"/> — see <see cref="WorkItemPump{T}"/>'s abort-aware constructor.</param>
	private async Task ProcessAsync(WorkflowWorkItem workItem, CancellationToken abortToken)
	{
		using IDisposable? dispatchScope = Logger.DispatchScope(workItem.InstanceId, workItem.ExecutionId);
		using IServiceScope? scope = ServiceScopeFactory?.CreateScope();
		using CancellationTokenSource renewCancellation = new();

		// Kept separate from abortToken, not merely linked into the combined token below, so the catch after
		// ProcessBatchAsync can tell the two apart: an abort must propagate as a plain OperationCanceledException
		// (the pump's own abort handling releases it, no backoff), while a lease loss must not — it is a failure
		// the pump should back off from immediately retrying only because ComputeBackoffSeconds special-cases
		// LeaseLostException, not because it looks like a cancellation.
		using CancellationTokenSource leaseLostSource = new();
		using CancellationTokenSource combined = CancellationTokenSource.CreateLinkedTokenSource(abortToken, leaseLostSource.Token);

		LockRenewalLoop renewalLoop = BuildRenewalLoop();
		Task? renewTask = renewalLoop.StartIfNeeded(
			() => workItem.LockedUntilUtc,
			workItem.InstanceId,
			RenewWorkItem is null ? null : ct => RenewWorkItem(workItem, ct),
			renewCancellation.Token,
			onLeaseLost: leaseLostSource.Cancel);

		try
		{
			await ProcessBatchAsync(workItem, scope?.ServiceProvider, combined.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (leaseLostSource.IsCancellationRequested)
		{
			throw new LeaseLostException($"The lease for workflow instance '{workItem.InstanceId}' was lost while it was being processed.", exception);
		}
		finally
		{
			if (renewTask is not null)
			{
				await renewCancellation.CancelAsync().ConfigureAwait(false);
				try
				{
					await renewTask.ConfigureAwait(false);
				}
				catch (Exception exception) when (!exception.IsFatal())
				{
					EngineLog.WorkflowRenewalStopFailed(Logger, _name, workItem.InstanceId, exception);
				}
			}
		}
	}

	private LockRenewalLoop BuildRenewalLoop() => new(_name, TimeProvider, Logger)
	{
		MinInterval = MinRenewalInterval,
		MaxInterval = MaxRenewalInterval,
		SafetyMargin = RenewalSafetyMargin,
		Metrics = Metrics,
	};

	/// <summary>Computes the delay before the next lock-renewal attempt, clamped to <c>[MinRenewalInterval, MaxRenewalInterval]</c>.</summary>
	/// <remarks>
	/// Thin forwarder onto the shared <see cref="LockRenewalLoop"/> (extracted so
	/// <c>StepDispatcher</c> can reuse the identical algorithm) — kept as a member here, rather than
	/// requiring callers to know about the shared helper, so it can still be proven as a pure function directly
	/// against this dispatcher's own configured properties, exactly as before the extraction.
	/// </remarks>
	internal TimeSpan ComputeRenewalDelay(DateTime lockedUntilUtc) => BuildRenewalLoop().ComputeDelay(lockedUntilUtc);

	private async Task ProcessBatchAsync(WorkflowWorkItem workItem, IServiceProvider? serviceProvider, CancellationToken cancellationToken)
	{
		long batchStartedAt = TimeProvider.GetTimestamp();
		WorkflowReplayState originalReplayState = workItem.ReplayState;

		// Computed against the PRE-batch status, before this batch's messages are folded in by Reconcile.
		// A rewind runs no turn of the workflow, so this must be decided before the normal replay path below ever
		// runs. It does replay the body, acting on nothing it asks for, where that is what tells a handled failure
		// apart.
		ExecutionRewoundRecord? rewindMessage = workItem.NewMessages.Select(m => m.Event).OfType<ExecutionRewoundRecord>().LastOrDefault();

		// A run again from a task is decided here too. It needs a finished execution; on a failed one, a rewind claimed
		// with it is applied instead.
		ExecutionRerunRecord? rerunMessage = workItem.NewMessages.Select(m => m.Event).OfType<ExecutionRerunRecord>().LastOrDefault();
		bool isRerunning = rerunMessage is not null && CanRunAgain(originalReplayState, rewindMessage is not null);

		bool isRewinding = !isRerunning
			&& rewindMessage is not null
			&& originalReplayState.ExecutionStartedEvent is not null
			&& originalReplayState.Status != WorkflowStatus.Running;

		// Read before reconciliation too. Failed is the only status a rewind revives.
		bool revivesFailed = isRewinding && originalReplayState.Status == WorkflowStatus.Failed;

		originalReplayState.AddEvent(new TurnStartedRecord { EventId = -1, Timestamp = TimeProvider.GetUtcNow().UtcDateTime });

		if (!Reconcile(originalReplayState, workItem.NewMessages, revivesFailed, isRerunning))
		{
			Metrics.RecordTurn(MetricName(originalReplayState), EngineMetrics.TURN_DISCARDED, TimeProvider.GetElapsedTime(batchStartedAt));
			EngineLog.WorkflowBatchDiscarded(Logger, _name);
			cancellationToken.ThrowIfCancellationRequested();
			await CheckpointAsync(BuildCheckpointRequest(workItem, originalReplayState, [], [], [], newExecution: null)).ConfigureAwait(false);
			return;
		}

		if (isRerunning)
		{
			await RerunAsync(workItem, originalReplayState, rerunMessage!, serviceProvider, batchStartedAt, cancellationToken).ConfigureAwait(false);
			return;
		}

		if (rerunMessage is not null)
		{
			EngineLog.WorkflowRerunRefused(Logger, _name, MetricName(originalReplayState), workItem.InstanceId, rerunMessage.FromSequenceNumber, WorkflowRerunRefusal.NotFinished, "The execution was not finished when the request arrived, or a rewind claimed with it was applied instead.");
		}

		// A terminate claimed with the rewind of a suspended instance wins, and the batch runs as an ordinary turn: a
		// rewound execution stays suspended, where the terminate would wait for a resume. One aimed at a failed
		// instance never gets this far (DR-7).
		if (isRewinding && !originalReplayState.NewEvents.Any(static recorded => recorded is ExecutionTerminatedRecord))
		{
			// The rewind's own context becomes the new execution's root, and the span covering this batch hangs off
			// it too: an operator who asked for a rewind should see everything it caused under the request they made.
			using Activity? rewindActivity = EngineTracing.StartRooted(
				ActivitySource,
				EngineTracing.SpanName(EngineTracing.WORKFLOW_SPAN, MetricName(originalReplayState)),
				ActivityKind.Server,
				EngineTracing.ParseContext(rewindMessage!.TraceParent, rewindMessage.TraceState));

			rewindActivity?.SetTag(EngineMetrics.WORKFLOW_NAME_TAG, MetricName(originalReplayState));
			rewindActivity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, workItem.InstanceId);
			rewindActivity?.SetTag(EngineMetrics.OUTCOME_TAG, EngineMetrics.TURN_REWOUND);

			List<WorkflowMessage> rewindTimerMessages = [];
			List<WorkflowMessage> rewindMessages = [];
			ApprovalChanges rewindApprovals = new();
			HashSet<int> runAgain = await FindFailuresToRunAgainAsync(workItem, originalReplayState, serviceProvider, cancellationToken).ConfigureAwait(false);
			WorkflowNewExecution rewindExecution = TranslateRewind(originalReplayState, rewindMessage, runAgain, revivesFailed, rewindTimerMessages, rewindMessages, rewindApprovals);
			string rewoundMetricName = MetricName(originalReplayState);
			Metrics.RecordTurn(rewoundMetricName, EngineMetrics.TURN_REWOUND, TimeProvider.GetElapsedTime(batchStartedAt));
			EngineLog.WorkflowRewound(Logger, _name, rewoundMetricName);
			cancellationToken.ThrowIfCancellationRequested();
			await CheckpointAsync(BuildCheckpointRequest(workItem, originalReplayState, [], rewindTimerMessages, rewindMessages, rewindExecution, approvals: rewindApprovals)).ConfigureAwait(false);
			return;
		}

		// A high DequeueCount here (every previous claim of this batch failed before ever reaching a checkpoint) is
		// deliberately NOT poisoned before the body ever runs: there is no exception object at this point to
		// classify by, so a crash loop caused by a genuinely transient store outage could not be told apart from
		// one caused by a real code/data problem — poisoning unconditionally would permanently fail a workflow a
		// recovered store would have let succeed. Instead this attempt runs for real; if it fails, the catch below
		// classifies the actual exception via ShouldPoisonAfterFailure, which already excludes exactly that class
		// of failure. The cost is one avoidable-but-harmless extra attempt in a genuine, structural crash loop.

		List<WorkflowMessage> stepMessages = [];
		List<WorkflowMessage> timerMessages = [];
		List<WorkflowMessage> workflowMessages = [];
		ApprovalChanges approvals = new();
		WorkflowNewExecution? newExecution = null;

		// Captured per generation and overwritten, so a chained continue-as-new publishes what the FINAL
		// generation reported — the earlier ones describe progress that has already been superseded.
		string? customStatus = null;
		IReadOnlyList<string>? pendingEvents = null;
		WorkflowReplayState currentReplayState = originalReplayState;
		int chainLength = 0;
		bool continuedAsNew;

		// What the turns log is held back until the batch is checkpointed, so a turn that runs again logs nothing twice.
		WorkflowTurnLogBuffer? turnLogs = BuildTurnLogs();

		try
		{
			do
			{
				continuedAsNew = false;

				// Checked once per generation, including the first: a lease already lost (or an abort already
				// requested) before this generation's body ever runs must stop the chain here rather than run a
				// turn whose checkpoint could race whoever now legitimately owns the claim.
				cancellationToken.ThrowIfCancellationRequested();

				// Reset per generation. Hoisting a single value out of this loop and never resetting it would let a
				// generation that produced no completion action inherit the previous generation's `continued_as_new`
				// and report it for a turn that is actually still running.
				long generationStartedAt = TimeProvider.GetTimestamp();
				string turnOutcome = EngineMetrics.TURN_RUNNING;
				FailureDetails? turnFailureDetails = null;

				WorkflowDefinition definition = ResolveDefinition(currentReplayState, serviceProvider);

				// Read from THIS generation's state, and only after resolution: a new instance carries its
				// ExecutionStarted event in the batch's messages rather than in its replay state, so reading before
				// Reconcile has folded them in would report every first turn as unresolved. Later generations have
				// their own seed state, and a continue-as-new may have changed the version.
				string metricName = MetricName(currentReplayState);
				EngineLog.WorkflowTurnStarted(Logger, _name, metricName);

				// Server: the worker side of a start request made elsewhere. Parented from what was persisted at start,
				// with a link for every external event this batch delivered — the raising turn does not wait for this
				// one, so those are links, not parents. Scoped to the loop body, so a chained continue-as-new closes
				// each generation's span before opening the next.
				ExecutionStartedRecord? startedEvent = currentReplayState.ExecutionStartedEvent;
				using Activity? activity = EngineTracing.StartRooted(
				ActivitySource,
				EngineTracing.SpanName(EngineTracing.WORKFLOW_SPAN, metricName),
				ActivityKind.Server,
				EngineTracing.ParseContext(startedEvent?.TraceParent, startedEvent?.TraceState),
				CollectEventLinks(currentReplayState, workItem.NewMessages));

				activity?.SetTag(EngineMetrics.WORKFLOW_NAME_TAG, metricName);
				activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, currentReplayState.Instance?.InstanceId);
				activity?.SetTag(EngineTracing.EXECUTION_ID_ATTRIBUTE, currentReplayState.Instance?.ExecutionId);

				// Every record this generation emits is stamped with THIS span's context, threaded down explicitly.
				// The translate methods are static and this dispatcher runs up to MaxConcurrentWorkItems batches at
				// once, so a "current turn context" field would be a data race — and reading Activity.Current inside a
				// translate method would work only for as long as translation stays synchronous.
				(string? turnTraceParent, string? turnTraceState) = EngineTracing.Capture(activity);

				WorkflowReplayState generationState = currentReplayState;
				(IReadOnlyList<WorkflowAction> actions, pendingEvents, IReadOnlyList<GlobalStepResult> globalResults) = await RunBodyAsync(workItem, generationState, definition, serviceProvider, logSink: turnLogs?.SinkFor(isNewExecution: chainLength > 0)).ConfigureAwait(false);

				// Decided before anything is translated, so the turn fails as a whole.
				if (!SupportsApprovals && FindApprovalToOpen(actions) is { } unsupported)
				{
					EngineLog.WorkflowApprovalUnsupported(Logger, _name, metricName, workItem.InstanceId);
					actions = [FailForUnsupportedApproval(metricName, unsupported)];
				}

				customStatus = ReadCustomStatus(definition, metricName);

				foreach (WorkflowAction action in actions)
				{
					switch (action)
					{
						case CompleteWorkflowAction { Status: WorkflowStatus.ContinuedAsNew } complete:
							chainLength++;
							if (chainLength > MaxContinueAsNewChainLength)
							{
								// The action says ContinuedAsNew but the checkpoint says Failed — deriving the outcome
								// from complete.Status here would report a real runaway-chain failure as a routine
								// continue-as-new, which is precisely the case an operator needs to see.
								turnOutcome = EngineMetrics.TURN_FAILED;
								turnFailureDetails = TranslateRunawayChainFailure(currentReplayState, complete, workflowMessages);
							}
							else
							{
								turnOutcome = EngineMetrics.TURN_CONTINUED_AS_NEW;
								currentReplayState = TranslateContinueAsNew(currentReplayState, complete, turnTraceParent, turnTraceState, out string newExecutionId);
								newExecution = new WorkflowNewExecution { NewExecutionId = newExecutionId, SeedState = currentReplayState, Reason = WorkflowNewExecutionReason.ContinueAsNew };
								continuedAsNew = true;
							}

							break;

						case CompleteWorkflowAction complete:
							turnOutcome = EngineMetrics.TurnOutcomeFor(complete.Status);
							turnFailureDetails = TranslateFinalCompletion(currentReplayState, complete, workflowMessages);
							break;

						default:
							TranslatePendingWork(currentReplayState, action, stepMessages, timerMessages, workflowMessages, approvals, turnTraceParent, turnTraceState);
							break;
					}
				}

				// After every action rather than inside the completion's case: a termination or a deadline can be
				// followed by an approval asked for later in the same batch, which must not outlive the execution either.
				// generationState, since a continue-as-new has already moved currentReplayState on to the next one.
				if (actions.Any(static action => action is CompleteWorkflowAction))
				{
					CloseApprovals(generationState, approvals);
				}

				// After the translation, so that a turn that is poisoned instead records none.
				RecordGlobalResults(generationState, globalResults, metricName);

				activity?.SetTag(EngineMetrics.OUTCOME_TAG, turnOutcome);
				if (string.Equals(turnOutcome, EngineMetrics.TURN_FAILED, StringComparison.Ordinal))
				{
					activity?.SetStatus(ActivityStatusCode.Error, turnOutcome);
					EngineLog.WorkflowTurnFailed(Logger, _name, metricName);

					// Only a FailureDetails DTO is ever available here, never a live Exception — hand-built to match
					// the exact shape Activity.AddException itself produces (event name and exception.* tag names),
					// since that method only accepts a live Exception and none is ever reconstructed from history.
					if (turnFailureDetails is not null)
					{
						activity?.AddEvent(new ActivityEvent(
							"exception",
							tags: new ActivityTagsCollection
							{
								["exception.type"] = turnFailureDetails.ErrorType,
								["exception.message"] = turnFailureDetails.ErrorMessage,
								["exception.stacktrace"] = turnFailureDetails.StackTrace,
							}));
						activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, turnFailureDetails.Category.ToString());
					}
				}

				// Once per generation, matching user middleware: a chained continue-as-new runs genuinely new
				// generations, and a metric that saw only the first would under-report the rest.
				Metrics.RecordTurn(metricName, turnOutcome, TimeProvider.GetElapsedTime(generationStartedAt));
				EngineLog.WorkflowTurnCompleted(Logger, _name, metricName, turnOutcome);
			}
			while (continuedAsNew);
		}
		catch (Exception exception) when (!exception.IsFatal() && exception is not OperationCanceledException && ShouldPoisonAfterFailure(exception, workItem.DequeueCount))
		{
			await PoisonAsync(workItem, originalReplayState, exception).ConfigureAwait(false);
			return;
		}

		// A lease lost (or abort requested) during the final generation's own execution, after the loop's own
		// per-generation check already passed, must still stop this checkpoint from racing whoever now owns it.
		cancellationToken.ThrowIfCancellationRequested();
		await CheckpointAsync(BuildCheckpointRequest(workItem, originalReplayState, stepMessages, timerMessages, workflowMessages, newExecution, customStatus, approvals, pendingEvents)).ConfigureAwait(false);
		turnLogs?.Flush(LogWriter!, workItem.InstanceId, originalReplayState.Instance?.ExecutionId ?? workItem.ExecutionId, newExecution?.NewExecutionId);
	}

	/// <summary>Builds the buffer one batch's workflow logs wait in, or <see langword="null"/> when none is kept.</summary>
	private WorkflowTurnLogBuffer? BuildTurnLogs()
		=> LogWriter is { } writer ? new WorkflowTurnLogBuffer(writer.MaxEntriesPerExecution) : null;

	/// <summary>Runs the workflow body over a replay state, inside the middleware pipeline, and returns what it decided.</summary>
	/// <returns>The actions the body asked for, and the events it is left waiting for, or <see langword="null"/> if it never ran.</returns>
	/// <remarks>
	/// User middleware wraps the workflow body itself, and runs once per generation rather than once per dispatched
	/// batch: a chained continue-as-new executes a genuinely new generation, with its own definition instance and replay
	/// state, and middleware that logged or timed only the first would silently under-report the rest. The engine's own
	/// work stays in the terminal stage.
	/// <para>
	/// Nothing is published from here: the caller decides what of the result a checkpoint carries, so that a replay made
	/// only to analyze a history publishes none of it. The same holds for what the body logs: it is captured only when
	/// <paramref name="logSink"/> is given, which a replay for analysis never is, and never while the body replays what it
	/// already did.
	/// </para>
	/// </remarks>
	private async Task<(IReadOnlyList<WorkflowAction> Actions, IReadOnlyList<string>? PendingEvents, IReadOnlyList<GlobalStepResult> GlobalResults)> RunBodyAsync(WorkflowWorkItem workItem, WorkflowReplayState state, WorkflowDefinition definition, IServiceProvider? serviceProvider, ReplayTrace? trace = null, Action<WorkflowLogEntry>? logSink = null)
	{
		DispatchContext dispatchContext = new();
		dispatchContext.SetProperty(workItem);
		dispatchContext.SetProperty(state);
		dispatchContext.SetProperty(definition);
		if (serviceProvider is not null)
		{
			// The explicit type argument matters: DispatchContext keys properties by typeof(T).FullName, so letting it
			// infer the concrete DI container type would store this under the wrong key -- middleware reads it back as
			// IServiceProvider (see IWorkflowWorkerBuilder's remarks on DispatchContext).
			dispatchContext.SetProperty<IServiceProvider>(serviceProvider);
		}

		IReadOnlyList<string>? pendingEvents = null;
		IReadOnlyList<GlobalStepResult> globalResults = [];
		await _pipeline.RunAsync(dispatchContext, ctx =>
		{
			WorkflowReplayExecutor executor = new(state, definition, PayloadSerializer, CarryOverExternalEvents) { Trace = trace };

			// Around the body alone: middleware also runs on every replay, and could not tell a new line from an old one.
			using (OpenCapture(logSink, executor))
			{
				ctx.SetProperty<IReadOnlyList<WorkflowAction>>(executor.Execute());
			}

			pendingEvents = executor.PendingEventNames;
			globalResults = executor.NewGlobalResults;
			return Task.CompletedTask;
		}).ConfigureAwait(false);

		// Null only when a middleware component short-circuited without calling through, which means the workflow body
		// never ran: emit no actions rather than inventing a completion for a turn that did not happen. What the body
		// waits for is then unknown too.
		return (dispatchContext.GetProperty<IReadOnlyList<WorkflowAction>>() ?? [], pendingEvents, globalResults);
	}

	/// <summary>Keeps the global step results a turn computed on its own turn record, and counts them.</summary>
	/// <remarks>
	/// The record is the one this turn added, also for a result computed while replaying an earlier turn: that turn's
	/// record is stored already. A replay run only to examine a history stores nothing.
	/// </remarks>
	private void RecordGlobalResults(WorkflowReplayState state, IReadOnlyList<GlobalStepResult> results, string metricName)
	{
		if (results.Count == 0)
		{
			return;
		}

		state.NewEvents.OfType<TurnStartedRecord>().Last().GlobalResults = [.. results];
		foreach (GlobalStepResult result in results)
		{
			Metrics.RecordGlobalStep(metricName, result.Step);
		}
	}

	/// <summary>Keeps what the body logs while it runs something for the first time.</summary>
	/// <returns>The open capture, or <see langword="null"/> when nothing is kept.</returns>
	private WorkflowLogScope? OpenCapture(Action<WorkflowLogEntry>? sink, WorkflowReplayExecutor executor)
		=> sink is not null && LogWriter is { } writer
			? WorkflowLogScope.Open(sink, writer.MaxEntryBytes, TimeProvider, isReplaying: () => executor.IsReplaying)
			: null;

	/// <summary>Reads the status the workflow publishes, after its body has run, so that it reflects this turn's progress.</summary>
	/// <remarks>
	/// A throwing override is a workflow-author bug in an optional, non-deterministic hook -- not in history and never
	/// replayed -- so it must not fail the whole turn: publish no status and keep checkpointing.
	/// </remarks>
	private string? ReadCustomStatus(WorkflowDefinition definition, string metricName)
	{
		try
		{
			return definition.GetStatus();
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			EngineLog.WorkflowCustomStatusHookThrew(Logger, _name, metricName, exception);
			return null;
		}
	}

	/// <summary>Records one action that does not end the execution, and queues what it sends.</summary>
	private static void TranslatePendingWork(
		WorkflowReplayState state,
		WorkflowAction action,
		List<WorkflowMessage> stepMessages,
		List<WorkflowMessage> timerMessages,
		List<WorkflowMessage> workflowMessages,
		ApprovalChanges approvals,
		string? traceParent,
		string? traceState)
	{
		switch (action)
		{
			case ScheduleStepAction schedule:
				TranslateSchedule(state, schedule, stepMessages, traceParent, traceState);
				break;

			case CreateTimerAction timer:
				TranslateTimer(state, timer, timerMessages, traceParent, traceState);
				break;

			case CreateSubWorkflowAction subWorkflow:
				TranslateSubWorkflow(state, subWorkflow, workflowMessages, traceParent, traceState);
				break;

			case SendEventAction sendEvent:
				TranslateSendEvent(state, sendEvent, workflowMessages, traceParent, traceState);
				break;

			case RecordVersionAction recordVersion:
				TranslateRecordVersion(state, recordVersion);
				break;

			case CallEntityAction callEntity:
				TranslateCallEntity(state, callEntity, workflowMessages, traceParent, traceState);
				break;

			case LockEntitiesAction lockEntities:
				TranslateLockEntities(state, lockEntities, workflowMessages, traceParent, traceState);
				break;

			case ReleaseEntityLocksAction releaseLocks:
				TranslateReleaseEntityLocks(state, releaseLocks, workflowMessages);
				break;

			case RequestApprovalAction requestApproval:
				TranslateRequestApproval(state, requestApproval, approvals);
				break;

			case CancelApprovalAction cancelApproval:
				TranslateCancelApproval(state, cancelApproval, approvals);
				break;
		}
	}
}
