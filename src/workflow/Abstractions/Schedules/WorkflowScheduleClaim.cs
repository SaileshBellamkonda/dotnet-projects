// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// A due schedule leased to one scheduler for one round.
/// </summary>
public sealed record WorkflowScheduleClaim
{
	/// <summary>Gets the schedule as it stood when it was claimed.</summary>
	public required WorkflowSchedule Schedule { get; init; }

	/// <summary>Gets the token that the completion of the round has to name.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets the time of the store's clock at the claim, in UTC. A round is planned against this time.</summary>
	public required DateTime Now { get; init; }

	/// <summary>Gets the ids of <see cref="WorkflowSchedule.RecentInstanceIds"/> whose instance is still running.</summary>
	/// <remarks>
	/// An instance counts while its status is not terminal, <see cref="WorkflowStatus.Pending"/> and
	/// <see cref="WorkflowStatus.Suspended"/> included, and while its <see cref="WorkflowScheduleTags.SCHEDULE_ID"/> tag
	/// still names this schedule. A purged instance does not count.
	/// </remarks>
	public required IReadOnlyList<string> RunningInstanceIds { get; init; }
}
