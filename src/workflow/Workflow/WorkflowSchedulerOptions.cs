// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Tuning for the opt-in scheduler registered by <see cref="WorkflowServiceCollectionExtensions.AddWorkflowScheduler"/>.
/// </summary>
public sealed class WorkflowSchedulerOptions
{
	/// <summary>Gets or sets how long the scheduler waits, once nothing is due, before it looks again.</summary>
	/// <value>Defaults to 5 seconds. A start is about this long after its due time at most.</value>
	public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets or sets how long a claimed schedule is kept from other schedulers.</summary>
	/// <value>
	/// Defaults to 30 seconds. A schedule whose round is not completed, because this process stopped or the store failed,
	/// is claimed again after this time.
	/// </value>
	public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the most instances one round starts.</summary>
	/// <value>
	/// Defaults to 10. It bounds how many late due times of a schedule with the
	/// <see cref="Schedules.WorkflowScheduleOverlapPolicy.AllowAll"/> policy start at once; the rest follow in the next
	/// round.
	/// </value>
	public int MaxStartsPerRound { get; set; } = 10;
}
