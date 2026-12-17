// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcher
{
	/// <summary>Finds the failed steps and sub-workflows a rewind runs again: those that stopped the run.</summary>
	/// <remarks>
	/// Not an attempt the workflow already retried (see <see cref="FindRetriedTaskIds"/>), and not a failure it handled
	/// (see <see cref="RewindFailureAnalysis"/>). The body is replayed only when history records work after a failure,
	/// since otherwise nothing can have come of one. When history does not replay with the registered workflow, even
	/// without the failed tasks, or replaying it throws, every failure with work recorded after it is kept: the rewound
	/// execution may then fail again, but keeping more failures never leaves a record the workflow no longer asks for.
	/// </remarks>
	private async Task<HashSet<int>> FindFailuresToRunAgainAsync(WorkflowWorkItem workItem, WorkflowReplayState state, IServiceProvider? serviceProvider, CancellationToken cancellationToken)
	{
		HashSet<int> failedTaskIds = [];
		foreach (WorkflowEvent evt in state.Events)
		{
			switch (evt)
			{
				case StepFailedRecord stepFailed:
					failedTaskIds.Add(stepFailed.TaskScheduledId);
					break;

				case SubWorkflowFailedRecord subFailed:
					failedTaskIds.Add(subFailed.TaskScheduledId);
					break;
			}
		}

		// An attempt already retried is not what is left to run again.
		failedTaskIds.ExceptWith(FindRetriedTaskIds(state.Events));

		// What the body has applied: nothing this batch claimed has had anything come of it yet.
		HashSet<int> followedByWork = RewindFailureAnalysis.FindFollowedByWork(state.PastEvents, failedTaskIds);
		if (followedByWork.Count == 0)
		{
			return failedTaskIds;
		}

		Exception? replayFailure = null;
		try
		{
			HashSet<int>? stopping = await RewindFailureAnalysis.FindStoppingAsync(
				state.PastEvents,
				failedTaskIds,
				followedByWork,
				history => ReplayHistoryAsync(workItem, history, serviceProvider),
				cancellationToken).ConfigureAwait(false);

			if (stopping is not null)
			{
				return stopping;
			}
		}
		catch (Exception exception) when (!exception.IsFatal() && exception is not OperationCanceledException)
		{
			replayFailure = exception;
		}

		EngineLog.WorkflowRewindReplayFailed(Logger, _name, MetricName(state), workItem.InstanceId, replayFailure);
		failedTaskIds.ExceptWith(followedByWork);
		return failedTaskIds;
	}

	/// <summary>Replays a history with its registered workflow, inside the middleware pipeline, only to report how it went.</summary>
	/// <exception cref="InvalidOperationException">A middleware component did not call through, so nothing was replayed.</exception>
	private async Task<ReplayTrace> ReplayHistoryAsync(WorkflowWorkItem workItem, IReadOnlyList<WorkflowEvent> history, IServiceProvider? serviceProvider)
	{
		WorkflowReplayState replayed = new(history);
		ReplayTrace trace = new();

		// A definition of its own for every replay: a workflow may keep state in its fields.
		await RunBodyAsync(workItem, replayed, ResolveDefinition(replayed, serviceProvider), serviceProvider, trace).ConfigureAwait(false);

		return trace.Replayed ? trace : throw new InvalidOperationException("A middleware component did not run the replay.");
	}

	/// <summary>Rewrites a terminal execution's history into a fresh execution, stripping every task that stopped the run and its pairing schedule event.</summary>
	/// <remarks>
	/// Every event of the FULL history (not just this batch's new events) that survives is copied into a brand-new
	/// <see cref="WorkflowReplayState"/>. Stripped are the failures in <paramref name="stoppingTaskIds"/>, whatever
	/// their severity, with the records that scheduled them (see <see cref="FindFailuresToRunAgainAsync"/>), not every
	/// failure. A failure the workflow handled stays, so that replay takes the same
	/// path through whatever it did about it; so does an attempt it already retried after a delay, while the retried
	/// call gets its whole budget again: replaying the rewind record restarts every retry loop whose delays history
	/// numbers (<see cref="TimerCreatedRecord.RetryAttempt"/>). A failure handled by work that was then followed by the
	/// body's own failure, such as one compensated and rethrown, therefore leaves nothing to run again, and the new
	/// execution fails as the old one did. The entire surviving history becomes the new
	/// execution's seed (routed through <see cref="WorkflowNewExecution"/>
	/// exactly like a continue-as-new transition) — <paramref name="state"/> itself is left as
	/// the original, terminal execution's own record, unmodified beyond the marker/rewind events this batch
	/// already appended before this method runs. The <c>default:</c> branch below copies every unhandled event —
	/// including this batch's own <see cref="TurnStartedRecord"/> marker and the triggering
	/// <see cref="ExecutionRewoundRecord"/> itself — by reference into <paramref name="workflowMessages"/>'s
	/// seed, so the exact same <see cref="WorkflowEvent"/> instances end up in both
	/// <c>request.ReplayState.NewEvents</c> (the old, terminal execution) and
	/// <c>request.NewExecution.SeedState.NewEvents</c> (the new execution) — a deliberate choice, not
	/// an oversight: no record taken from history is changed after it is read (a turn record's global step results are
	/// set only on the record the running turn added, and one that loses some here is copied), so sharing
	/// the reference across two persisted histories is safe — it costs one allocation fewer per rewind and is
	/// pinned by <c>RewindAloneAtTerminalInstance_MintsNewExecutionAndSelfTriggerMessage</c>'s explicit
	/// <c>Assert.Same</c> checks. A rewound execution also inherits whatever non-terminal status marker survives
	/// the strip verbatim — most notably <see cref="ExecutionSuspendedRecord"/> is carried forward unchanged,
	/// so rewinding a suspended instance mints a new execution that itself starts
	/// <see cref="WorkflowStatus.Suspended"/>, not <see cref="WorkflowStatus.Running"/> — a genuinely surprising but
	/// correct outcome, pinned by <c>Rewind_SuspendedInstance_IsAllowed</c>. Such an execution gets no self-trigger:
	/// nothing may run before a resume, and a rewind message reaching an instance that is not running is read as
	/// another rewind request, which would repeat without end.
	/// <para>
	/// A task still outstanding is not issued again. Its result is addressed to the execution that asked, so the new
	/// start record lists that execution and reconciliation takes the result (DR-5).
	/// </para>
	/// <para>
	/// A queued timer is addressed to the execution that created it, so reconciliation drops it as stale once the
	/// rewind lands. Every timer history has not seen fire is therefore queued again for the new execution, at its
	/// original instant. That includes a timer that came due and was claimed with the rewind, as well as one the body
	/// has since canceled and a deadline since replaced: history cannot tell the last two apart, and their firing
	/// resolves nothing.
	/// </para>
	/// <para>
	/// An approval nobody decided or withdrew is asked for again, in place: the new execution's request keeps its task
	/// id and gets a new approval id and an expiry counted from the rewind, the checkpoint opens it and the old one is
	/// closed. A timeout counts as a failure: one that timed out is asked for again the same way, the timeout stripped,
	/// unless the workflow went on to record work the rewind keeps (see <see cref="FindTimeoutsToAskAgain"/>); the store
	/// already holds the old one as decided, so there is nothing to close. An approval granted or denied is a successful
	/// result and keeps its decision and reason, as a completed step keeps its result.
	/// </para>
	/// </remarks>
	private static WorkflowNewExecution TranslateRewind(WorkflowReplayState state, ExecutionRewoundRecord rewindMessage, HashSet<int> stoppingTaskIds, bool revivesFailed, List<WorkflowMessage> timerMessages, List<WorkflowMessage> workflowMessages, ApprovalChanges approvals)
	{
		string newExecutionId = Guid.NewGuid().ToString("N");
		WorkflowReplayState seedState = new();
		List<WorkflowMessage> childRewindMessages = [];
		WorkflowInstanceId rewoundInstance = new() { InstanceId = state.Instance!.InstanceId, ExecutionId = newExecutionId };
		DateTime rewoundAt = TurnTime(state);
		HashSet<string> unansweredApprovals = FindUnansweredApprovals(state).Select(requested => requested.ApprovalId).ToHashSet(StringComparer.Ordinal);
		HashSet<string> timedOutApprovals = FindTimeoutsToAskAgain(state.Events, stoppingTaskIds);

		// A global step result above every recorded task, removed ones included, reached nothing history keeps. Where a
		// failure is undone it may have been computed while handling that failure, so it is left to be computed again.
		bool dropsUnusedResults = revivesFailed || stoppingTaskIds.Count > 0 || timedOutApprovals.Count > 0;
		int lastRecordedTaskId = state.Events.Where(RewindFailureAnalysis.IsRecordedWork).Select(static recorded => recorded.EventId).DefaultIfEmpty(-1).Max();

		foreach (WorkflowEvent evt in state.Events)
		{
			switch (evt)
			{
				case StepScheduledRecord scheduled when stoppingTaskIds.Contains(scheduled.EventId):
					continue;

				case ApprovalRequestedRecord requested when unansweredApprovals.Contains(requested.ApprovalId) || timedOutApprovals.Contains(requested.ApprovalId):
					ApprovalRequestedRecord reissued = ReissueApproval(requested, rewoundAt);
					seedState.AddEvent(reissued);
					approvals.Opened.Add(DescribeApproval(rewoundInstance, reissued, rewoundAt));

					// A decided approval is complete in the store already: only an open one is left to close.
					if (unansweredApprovals.Contains(requested.ApprovalId))
					{
						approvals.Closed.Add(requested.ApprovalId);
					}

					continue;

				case ApprovalResolvedRecord resolved when timedOutApprovals.Contains(resolved.ApprovalId):
				case StepFailedRecord stepFailed when stoppingTaskIds.Contains(stepFailed.TaskScheduledId):
				case SubWorkflowFailedRecord subFailed when stoppingTaskIds.Contains(subFailed.TaskScheduledId):
				case ExecutionCompletedRecord:
					continue;

				case TurnStartedRecord { GlobalResults: not null } turn when dropsUnusedResults:
					seedState.AddEvent(KeepResultsUpTo(turn, lastRecordedTaskId));
					continue;

				case ExecutionStartedRecord started:
					seedState.AddEvent(CloneStartedForRewind(started, newExecutionId, rewindMessage.ParentExecutionId, rewindMessage.TraceParent, rewindMessage.TraceState));
					continue;

				case SubWorkflowCreatedRecord subCreated when stoppingTaskIds.Contains(subCreated.EventId):
					seedState.AddEvent(subCreated);
					childRewindMessages.Add(new WorkflowMessage
					{
						// The child's rewind inherits the request's context, so rewinding a parent shows up as one
						// trace covering the parent and every child it revived. This record DOES reach the child's
						// history — DR-3 does not trip on a rewind arriving alone, DR-5 is skipped because the
						// message carries no execution id, and DR-6 does not trip at a terminal child.
						Event = new ExecutionRewoundRecord
						{
							EventId = -1,
							Reason = rewindMessage.Reason,
							ParentExecutionId = newExecutionId,
							InstanceId = subCreated.InstanceId,
							TraceParent = rewindMessage.TraceParent,
							TraceState = rewindMessage.TraceState,
						},
						Instance = new WorkflowInstanceId { InstanceId = subCreated.InstanceId! },
					});
					continue;

				default:
					seedState.AddEvent(evt);
					continue;
			}
		}

		seedState.AddEvent(new TurnCompletedRecord { EventId = -1 });

		if (childRewindMessages.Count == 0 && seedState.Status != WorkflowStatus.Suspended)
		{
			// No sub-workflow is run again — this instance is a terminal leaf. A "dummy" self
			// message (never added to history — DR-6 already consumes an ExecutionRewound arriving while Running)
			// is the only thing that actually reruns the freshly-seeded execution. A suspended one is left for a
			// resume to wake: DR-6 would not consume the message there.
			childRewindMessages.Add(new WorkflowMessage
			{
				Event = new ExecutionRewoundRecord { EventId = -1, Reason = string.Empty },
				Instance = new WorkflowInstanceId { InstanceId = state.Instance!.InstanceId, ExecutionId = newExecutionId },
			});
		}

		workflowMessages.AddRange(childRewindMessages);

		HashSet<int> firedTimerIds = [.. state.Events.OfType<TimerFiredRecord>().Select(fired => fired.TimerId)];
		timerMessages.AddRange(state.Events
			.OfType<TimerCreatedRecord>()
			.Where(created => !firedTimerIds.Contains(created.EventId))
			.Select(created => new WorkflowMessage
			{
				Event = new TimerFiredRecord { EventId = -1, TimerId = created.EventId, FireAt = created.FireAt },
				Instance = rewoundInstance,
			}));

		return new WorkflowNewExecution { NewExecutionId = newExecutionId, SeedState = seedState, Reason = WorkflowNewExecutionReason.Rewind };
	}
}
