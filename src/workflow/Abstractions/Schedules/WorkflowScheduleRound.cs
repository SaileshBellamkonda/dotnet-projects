// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// What one round of the scheduler does to a claimed schedule.
/// </summary>
/// <remarks>
/// The times and <see cref="LastError"/> are the values the schedule has after the round: each replaces the stored one,
/// and <see langword="null"/> clears it. The increments are added to the stored counts.
/// </remarks>
public sealed record WorkflowScheduleRound
{
	/// <summary>Gets the id of the claimed schedule.</summary>
	public required string ScheduleId { get; init; }

	/// <summary>Gets <see cref="WorkflowScheduleClaim.LockToken"/> of the claim.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets the instances to create, in the order of their due times.</summary>
	public IReadOnlyList<CreateWorkflowRequest> Starts { get; init; } = [];

	/// <summary>Gets the messages that terminate the running instances.</summary>
	/// <remarks>The store queues them only when it creates at least one of <see cref="Starts"/>.</remarks>
	public IReadOnlyList<WorkflowOutboundMessage> Terminations { get; init; } = [];

	/// <summary>Gets the next due time in UTC, or <see langword="null"/> when there is none.</summary>
	public required DateTime? NextDueAt { get; init; }

	/// <summary>Gets the UTC instant at which the schedule can be claimed again, or <see langword="null"/> for never.</summary>
	/// <remarks>It differs from <see cref="NextDueAt"/> when the scheduler has to look again sooner or later than that.</remarks>
	public required DateTime? NextActionAt { get; init; }

	/// <summary>Gets the latest due time acted on so far, or <see langword="null"/> when there is none.</summary>
	public required DateTime? LastDueAt { get; init; }

	/// <summary>Gets the due time that waits for the running instance to end, or <see langword="null"/> when none waits.</summary>
	public required DateTime? BufferedDueAt { get; init; }

	/// <summary>Gets how many due times this round counts as missed.</summary>
	public long MissedIncrement { get; init; }

	/// <summary>Gets how many due times this round counts as skipped.</summary>
	public long SkippedIncrement { get; init; }

	/// <summary>Gets what went wrong in this round, or <see langword="null"/> when nothing did.</summary>
	public required string? LastError { get; init; }
}
