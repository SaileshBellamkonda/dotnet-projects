// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>What running a finished execution again from one of its tasks would do.</summary>
internal sealed record RerunPreviewResponse
{
	/// <summary>Gets the tasks that would run again, approvals asked again among them, in history order.</summary>
	public required IReadOnlyList<RerunTaskResponse> TasksToRun { get; init; }

	/// <summary>Gets the names of the external events the new execution would be given again, one per event.</summary>
	public required IReadOnlyList<string> EventsToDeliver { get; init; }

	/// <summary>Gets the instance ids of the entities whose locks would be released.</summary>
	public required IReadOnlyList<string> LocksToRelease { get; init; }

	/// <summary>Gets the timers that would be set again.</summary>
	public required IReadOnlyList<RerunTimerResponse> TimersToSet { get; init; }

	/// <summary>Maps a plan that carries no refusal onto this API's shape.</summary>
	/// <param name="plan">The plan to map.</param>
	/// <returns>The mapped response.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
	public static RerunPreviewResponse From(WorkflowRerunPlan plan)
	{
		ArgumentNullException.ThrowIfNull(plan);

		return new RerunPreviewResponse
		{
			TasksToRun = [.. plan.TasksToRun.Select(static task => new RerunTaskResponse { SequenceNumber = task.SequenceNumber, TaskId = task.TaskId, Kind = task.Kind, Name = task.Name })],
			EventsToDeliver = plan.EventsToDeliver,
			LocksToRelease = plan.LocksToRelease,
			TimersToSet =
			[
				.. plan.PendingTimers.Select(static timer => new RerunTimerResponse
				{
					TimerId = timer.EventId,
					EventName = timer.EventName,
					IsExecutionDeadline = timer.IsExecutionDeadline,
					FireAt = timer.IsExecutionDeadline ? timer.FireAt : null,
				}),
			],
		};
	}
}
