// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Tells the failed steps and sub-workflows a workflow handled from those that stopped its run, which are the ones a
/// rewind runs again.
/// </summary>
/// <remarks>
/// A failure was handled when something history records came of it: a compensation, the next step, a message, a
/// withdrawn approval. History does not say which record came of what, so the workflow is replayed with the failure left
/// out: it handled the failure if replay then disagrees with the history, or asks for a recorded task while applying a
/// different event.
/// <para>
/// A failure nothing recorded came of is taken to have stopped the run. That includes one a parallel branch caught
/// without anything being recorded about it, which replay cannot tell from a failure that ended the branch.
/// </para>
/// <para>
/// A failure after which history records no work at all needs no replay: nothing can have come of it, and leaving it
/// out cannot make the history disagree with the workflow.
/// </para>
/// </remarks>
internal static class RewindFailureAnalysis
{
	/// <summary>Finds the failed tasks after whose failure history records more work, so that the workflow may have handled them.</summary>
	/// <param name="history">The history the workflow has applied, in stored order.</param>
	/// <param name="failedTaskIds">The failed tasks in question.</param>
	/// <returns>Those of <paramref name="failedTaskIds"/> with work recorded after their failure.</returns>
	public static HashSet<int> FindFollowedByWork(IReadOnlyList<WorkflowEvent> history, HashSet<int> failedTaskIds)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentNullException.ThrowIfNull(failedTaskIds);

		HashSet<int> followed = [];
		List<int> failedSinceLastWork = [];
		foreach (WorkflowEvent evt in history)
		{
			if (FailedTaskId(evt) is { } taskId && failedTaskIds.Contains(taskId))
			{
				failedSinceLastWork.Add(taskId);
			}
			else if (IsRecordedWork(evt))
			{
				followed.UnionWith(failedSinceLastWork);
				failedSinceLastWork.Clear();
			}
		}

		return followed;
	}

	/// <summary>Finds the failed tasks that stopped the run, by replaying the history without some of the failures.</summary>
	/// <param name="history">The history the workflow has applied, in stored order.</param>
	/// <param name="failedTaskIds">The failed tasks in question.</param>
	/// <param name="followedByWork">Those of them <see cref="FindFollowedByWork"/> returns.</param>
	/// <param name="replay">Replays a history with the registered workflow.</param>
	/// <param name="cancellationToken">A token observed before each replay.</param>
	/// <returns>
	/// The tasks to run again, whose failures can all be left out together without changing what comes of the rest; or
	/// <see langword="null"/> if the history does not replay, so nothing can be told.
	/// </returns>
	/// <remarks>
	/// A history that does not replay as it stands, the workflow's code having changed, may still replay with every
	/// failed task left out, when what changed is one of them: they are then all returned.
	/// <para>Cancellation is observed between replays: a replay itself runs to completion.</para>
	/// </remarks>
	public static async Task<HashSet<int>?> FindStoppingAsync(
		IReadOnlyList<WorkflowEvent> history,
		HashSet<int> failedTaskIds,
		HashSet<int> followedByWork,
		Func<IReadOnlyList<WorkflowEvent>, Task<ReplayTrace>> replay,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentNullException.ThrowIfNull(failedTaskIds);
		ArgumentNullException.ThrowIfNull(followedByWork);
		ArgumentNullException.ThrowIfNull(replay);

		cancellationToken.ThrowIfCancellationRequested();
		ReplayTrace original = await replay(history).ConfigureAwait(false);
		if (original.Diverged)
		{
			// Without the records a rewind strips: a failed step's scheduling record goes with its failure.
			cancellationToken.ThrowIfCancellationRequested();
			ReplayTrace stripped = await replay([.. history.Where(evt => !(evt is StepScheduledRecord step && failedTaskIds.Contains(step.EventId)) && !IsFailureOf(evt, failedTaskIds))]).ConfigureAwait(false);
			return stripped.Diverged ? null : failedTaskIds;
		}

		List<WorkflowEvent> work = [.. history.Where(IsRecordedWork)];
		HashSet<int> stopping = [.. failedTaskIds.Where(taskId => !followedByWork.Contains(taskId))];

		// A failure the workflow asked for a recorded task on was handled, which needs no further replay to tell.
		HashSet<int> open = [.. followedByWork];
		foreach (WorkflowEvent recorded in work)
		{
			if (original.TaskCauses.TryGetValue(recorded.EventId, out WorkflowEvent? cause) && FailedTaskId(cause) is { } handled)
			{
				open.Remove(handled);
			}
		}

		if (open.Count == 0)
		{
			return stopping;
		}

		HashSet<int> all = [.. stopping, .. open];
		if (await ChangesNothingAsync(all).ConfigureAwait(false))
		{
			return all;
		}

		// One at a time, the latest failure first, since several may only matter together.
		for (int index = history.Count - 1; index >= 0; index--)
		{
			if (FailedTaskId(history[index]) is { } taskId && open.Remove(taskId))
			{
				stopping.Add(taskId);
				if (!await ChangesNothingAsync(stopping).ConfigureAwait(false))
				{
					stopping.Remove(taskId);
				}
			}
		}

		return stopping;

		// Whether every recorded task is still asked for, and on the same event, with these failures left out.
		async Task<bool> ChangesNothingAsync(HashSet<int> leftOut)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ReplayTrace trial = await replay([.. history.Where(evt => !IsFailureOf(evt, leftOut))]).ConfigureAwait(false);
			return !trial.Diverged
				&& work.TrueForAll(recorded => ReferenceEquals(original.TaskCauses.GetValueOrDefault(recorded.EventId), trial.TaskCauses.GetValueOrDefault(recorded.EventId)));
		}
	}

	/// <summary>Gets the id of the task an event reports the failure of, or <see langword="null"/> if it reports none.</summary>
	private static int? FailedTaskId(WorkflowEvent evt)
		=> evt switch
		{
			StepFailedRecord step => step.TaskScheduledId,
			SubWorkflowFailedRecord subWorkflow => subWorkflow.TaskScheduledId,
			_ => null,
		};

	/// <summary>Determines whether an event reports the failure of one of <paramref name="taskIds"/>.</summary>
	private static bool IsFailureOf(WorkflowEvent evt, HashSet<int> taskIds)
		=> FailedTaskId(evt) is { } taskId && taskIds.Contains(taskId);

	/// <summary>Determines whether a record is one replay matches against something the workflow asked for.</summary>
	/// <param name="evt">The record.</param>
	/// <returns><see langword="true"/> when <paramref name="evt"/> records a task, under its <see cref="WorkflowEvent.EventId"/>.</returns>
	public static bool IsRecordedWork(WorkflowEvent evt)
		=> evt is StepScheduledRecord or TimerCreatedRecord or SubWorkflowCreatedRecord or EventSentRecord
			or EntityCallScheduledRecord or EntityLockRequestedRecord or EntityLockReleasedRecord
			or ApprovalRequestedRecord or ApprovalCanceledRecord;
}
