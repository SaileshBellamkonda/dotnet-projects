// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcher
{
	/// <summary>Gets a turn record without the global step results above <paramref name="lastTaskId"/>.</summary>
	/// <returns><paramref name="turn"/> itself when it loses none, else a copy: the record is the old execution's too.</returns>
	private static TurnStartedRecord KeepResultsUpTo(TurnStartedRecord turn, int lastTaskId)
	{
		List<GlobalStepResult> kept = [.. turn.GlobalResults!.Where(result => result.TaskId <= lastTaskId)];

		return kept.Count == turn.GlobalResults!.Count
			? turn
			: new TurnStartedRecord
			{
				EventId = turn.EventId,
				Timestamp = turn.Timestamp,
				IsPlayed = turn.IsPlayed,
				GlobalResults = kept.Count == 0 ? null : kept,
			};
	}

	/// <summary>Finds the failed steps and sub-workflows the workflow went on to attempt again after a delay.</summary>
	/// <remarks>
	/// A retry loop answers a failure with a delay timer, recorded by the turn that processes the failure, and makes
	/// the next attempt once it fires. Rewinding such an attempt away would leave its delay in history with nothing to
	/// produce it, so replay would reject the new execution; kept, it replays as it happened and only the attempt
	/// nothing followed is run again. A delay records the attempt it follows
	/// (<see cref="TimerCreatedRecord.RetryAttempt"/>); one recorded without that looks like any plain timer, so the
	/// shape is all there is to go by (see <see cref="FindDelayedFailures"/>). The next attempt is a task scheduled
	/// after the delay that calls the same thing, whatever its input, or, since one attempt can schedule several steps
	/// and fail at a different one each time, a step recorded as the following attempt. Sub-workflows record no attempt
	/// number.
	/// </remarks>
	private static HashSet<int> FindRetriedTaskIds(IReadOnlyList<WorkflowEvent> history)
	{
		Dictionary<int, ScheduledCall> calls = [];
		List<int> failedThisTurn = [];
		List<int> undelayed = [];
		Dictionary<int, int[]> delayedByTimer = [];
		List<int> delayOver = [];
		HashSet<int> retried = [];

		foreach (WorkflowEvent evt in InReplayOrder(history))
		{
			switch (evt)
			{
				case TurnStartedRecord:
					failedThisTurn.Clear();
					break;

				case StepFailedRecord stepFailed:
					failedThisTurn.Add(stepFailed.TaskScheduledId);
					undelayed.Add(stepFailed.TaskScheduledId);
					break;

				case SubWorkflowFailedRecord subFailed:
					failedThisTurn.Add(subFailed.TaskScheduledId);
					undelayed.Add(subFailed.TaskScheduledId);
					break;

				case TimerCreatedRecord { EventName: null, IsExecutionDeadline: false } timer:
					int[] failures = FindDelayedFailures(timer, failedThisTurn, undelayed, calls);
					if (failures.Length > 0)
					{
						delayedByTimer[timer.EventId] = failures;
						undelayed.RemoveAll(taskId => Array.IndexOf(failures, taskId) >= 0);
					}

					break;

				case TimerFiredRecord fired when delayedByTimer.Remove(fired.TimerId, out int[]? delayed):
					delayOver.AddRange(delayed);
					break;

				case StepScheduledRecord step:
					ScheduledCall stepCall = new(IsSubWorkflow: false, step.Name, step.Version, step.Input, step.Attempt);
					calls[step.EventId] = stepCall;
					ClaimRetried(step.EventId, stepCall, calls, delayOver, retried);
					break;

				case SubWorkflowCreatedRecord sub:
					ScheduledCall subCall = new(IsSubWorkflow: true, sub.Name, sub.Version, sub.Input, Attempt: null);
					calls[sub.EventId] = subCall;
					ClaimRetried(sub.EventId, subCall, calls, delayOver, retried);
					break;
			}
		}

		return retried;
	}

	/// <summary>Finds the failures a timer may be the retry delay for.</summary>
	/// <remarks>
	/// Those of its own turn. A delay that numbers its attempt also takes the failed steps of that attempt from earlier
	/// turns: one attempt can run several steps and see their results turns apart, and the delay follows the last.
	/// </remarks>
	private static int[] FindDelayedFailures(TimerCreatedRecord timer, List<int> failedThisTurn, List<int> undelayed, Dictionary<int, ScheduledCall> calls)
		=> timer.RetryAttempt is { } attempt
			? [.. failedThisTurn, .. undelayed.Where(id => !failedThisTurn.Contains(id) && calls.TryGetValue(id, out ScheduledCall? call) && call.Attempt == attempt)]
			: [.. failedThisTurn];

	/// <summary>Marks as retried the one failed task, if any, that a newly scheduled task is the next attempt of.</summary>
	private static void ClaimRetried(int taskId, ScheduledCall next, Dictionary<int, ScheduledCall> calls, List<int> delayOver, HashSet<int> retried)
	{
		// Never itself: a failed replay can record a task a second time under the id it already had.
		bool Matches(int failedId, Func<ScheduledCall, bool> isPreviousAttempt)
			=> failedId != taskId && calls.TryGetValue(failedId, out ScheduledCall? failed) && isPreviousAttempt(failed);

		// The closest match first: the same call, the same target with another input, then the attempt before this one.
		int index = delayOver.FindIndex(id => Matches(id, failed => failed == next with { Attempt = failed.Attempt }));
		if (index < 0)
		{
			index = delayOver.FindIndex(id => Matches(id, failed => failed == next with { Attempt = failed.Attempt, Input = failed.Input }));
		}

		if (index < 0 && next.Attempt is { } attempt)
		{
			index = delayOver.FindIndex(id => Matches(id, failed => failed.Attempt == attempt - 1));
		}

		if (index >= 0)
		{
			retried.Add(delayOver[index]);
			delayOver.RemoveAt(index);
		}
	}

	/// <summary>Orders a history the way replay applies it: what arrives while the execution is suspended applies at the resume.</summary>
	private static IEnumerable<WorkflowEvent> InReplayOrder(IReadOnlyList<WorkflowEvent> history)
	{
		List<WorkflowEvent>? held = null;
		foreach (WorkflowEvent evt in history)
		{
			if (evt is ExecutionSuspendedRecord)
			{
				held ??= [];
			}
			else if (held is null || evt is TurnStartedRecord)
			{
				yield return evt;
			}
			else if (evt is ExecutionResumedRecord)
			{
				foreach (WorkflowEvent arrived in held)
				{
					yield return arrived;
				}

				held = null;
			}
			else
			{
				held.Add(evt);
			}
		}
	}

	/// <summary>Copies a terminal execution's start record into the fresh execution a rewind mints.</summary>
	/// <remarks>
	/// The trace context is <strong>re-rooted from the rewind request</strong>, not copied from
	/// <paramref name="started"/>. Carrying the original forward would parent every post-rewind turn onto a span
	/// that ended before anyone asked for the rewind, and would make the context the client stamped at
	/// <c>RewindAsync</c> the parent of nothing. Falls back to the original only when the rewind carries none, so a
	/// rewind requested outside a trace still keeps whatever lineage the instance had.
	/// <para>
	/// Hand-listed property-by-property because <see cref="ExecutionStartedRecord"/> is a sealed class rather than
	/// a record, there is no <c>with</c> to make the copy total, so a property added to that type and not added
	/// here is dropped silently, with no compiler warning.
	/// </para>
	/// </remarks>
	private static ExecutionStartedRecord CloneStartedForRewind(ExecutionStartedRecord started, string newExecutionId, string? parentExecutionId, string? rewindTraceParent, string? rewindTraceState)
	{
		ParentWorkflowInfo? newParent = started.Parent;
		if (!string.IsNullOrWhiteSpace(parentExecutionId) && newParent is not null)
		{
			newParent = newParent with { Instance = newParent.Instance with { ExecutionId = parentExecutionId } };
		}

		return new ExecutionStartedRecord
		{
			EventId = started.EventId,
			Input = started.Input,
			Name = started.Name,
			Version = started.Version,
			Instance = started.Instance! with { ExecutionId = newExecutionId },
			Parent = newParent,
			Tags = started.Tags,
			ScheduledStartTime = started.ScheduledStartTime,
			Deadline = started.Deadline,
			TraceParent = rewindTraceParent ?? started.TraceParent,
			TraceState = rewindTraceParent is null ? started.TraceState : rewindTraceState,

			// Appended, never replaced: work asked for by any of them can still be outstanding.
			RewoundFromExecutionIds = [.. started.RewoundFromExecutionIds ?? [], started.Instance!.ExecutionId!],
			RerunFromExecutionIds = started.RerunFromExecutionIds,

			// So that a step run again receives the identifiers it was given the first time.
			GuidSeed = started.GuidSeed ?? started.Instance!.ExecutionId,
			IsHidden = started.IsHidden,
			FairnessKey = started.FairnessKey,
		};
	}

	/// <summary>Copies a finished execution's start record into the execution that runs it again from a task.</summary>
	/// <remarks>
	/// Hand-listed for the reason given on <see cref="CloneStartedForRewind"/>. The trace context is re-rooted from the
	/// request. <see cref="ExecutionStartedRecord.RewoundFromExecutionIds"/> is deliberately dropped: see
	/// <see cref="PrepareRerunAsync"/>.
	/// </remarks>
	private static ExecutionStartedRecord CloneStartedForRerun(ExecutionStartedRecord started, string newExecutionId, ExecutionRerunRecord request)
		=> new()
		{
			EventId = started.EventId,
			Input = started.Input,
			Name = started.Name,
			Version = started.Version,
			Instance = started.Instance! with { ExecutionId = newExecutionId },
			Parent = started.Parent,
			Tags = started.Tags,
			ScheduledStartTime = started.ScheduledStartTime,
			Deadline = started.Deadline,
			TraceParent = request.TraceParent ?? started.TraceParent,
			TraceState = request.TraceParent is null ? started.TraceState : request.TraceState,
			RerunFromExecutionIds = [.. started.RerunFromExecutionIds ?? [], .. started.RewoundFromExecutionIds ?? [], started.Instance!.ExecutionId!],
			GuidSeed = started.GuidSeed ?? started.Instance!.ExecutionId,
			IsHidden = started.IsHidden,
			FairnessKey = started.FairnessKey,
		};

	private static IReadOnlyDictionary<string, string>? MergeTags(IReadOnlyDictionary<string, string>? actionTags, IReadOnlyDictionary<string, string>? inheritedTags)
	{
		if (actionTags is null)
		{
			return inheritedTags;
		}

		if (inheritedTags is null)
		{
			return actionTags;
		}

		Dictionary<string, string> merged = new(inheritedTags, StringComparer.Ordinal);
		foreach (KeyValuePair<string, string> pair in actionTags)
		{
			merged[pair.Key] = pair.Value;
		}

		return merged;
	}
}
