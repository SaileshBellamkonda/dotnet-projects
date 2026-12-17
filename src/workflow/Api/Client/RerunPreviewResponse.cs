// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>What running a finished execution again from one of its tasks would do.</summary>
public sealed record RerunPreviewResponse
{
	/// <summary>Gets the tasks that would run again, in history order; their side effects happen again.</summary>
	/// <remarks>
	/// Approvals asked again are among them, with the <see cref="RerunTaskResponse.Kind"/> <c>ApprovalRequested</c>. The
	/// new execution runs what the workflow asks for then, which need not be these tasks.
	/// </remarks>
	public required IReadOnlyList<RerunTaskResponse> TasksToRun { get; init; }

	/// <summary>Gets the names of the external events the new execution would be given again, one per event.</summary>
	public required IReadOnlyList<string> EventsToDeliver { get; init; }

	/// <summary>Gets the instance ids of the entities whose locks would be released.</summary>
	/// <remarks>One the new execution locks again at once is left held for it.</remarks>
	public required IReadOnlyList<string> LocksToRelease { get; init; }

	/// <summary>Gets the timers that would be set again.</summary>
	/// <remarks>A history records no cancellation, so a canceled timer that never fired is among them.</remarks>
	public required IReadOnlyList<RerunTimerResponse> TimersToSet { get; init; }
}
