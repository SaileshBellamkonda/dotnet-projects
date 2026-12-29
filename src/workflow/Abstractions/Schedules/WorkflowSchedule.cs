// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// A stored schedule: its definition and where it stands.
/// </summary>
public sealed record WorkflowSchedule
{
	/// <summary>Gets what the schedule starts and when.</summary>
	public required WorkflowScheduleDefinition Definition { get; init; }

	/// <summary>Gets a value indicating whether the schedule is paused, so that nothing is due.</summary>
	public bool Paused { get; init; }

	/// <summary>Gets the revision that an update has to name.</summary>
	/// <remarks>
	/// It rises with every update, pause and resume. A round of the scheduler leaves it as it is. A new schedule starts
	/// above the revision of every schedule deleted from the hub, so it can start above 1.
	/// </remarks>
	public required long Revision { get; init; }

	/// <summary>Gets the next due time in UTC, or <see langword="null"/> when there is none, as for a paused or ended schedule.</summary>
	public DateTime? NextDueAt { get; init; }

	/// <summary>Gets the latest due time that the scheduler has acted on, or <see langword="null"/> when there is none.</summary>
	public DateTime? LastDueAt { get; init; }

	/// <summary>Gets the ids of the instances that the scheduler started most recently, oldest first.</summary>
	/// <remarks>At most <see cref="WorkflowScheduleLimits.MAX_RECENT_INSTANCE_IDS"/>. Manual starts and backfills are not listed.</remarks>
	public IReadOnlyList<string> RecentInstanceIds { get; init; } = [];

	/// <summary>Gets the due time that waits for the running instance to end, or <see langword="null"/> when none waits.</summary>
	public DateTime? BufferedDueAt { get; init; }

	/// <summary>Gets how many due times were missed because they were older than the catch-up window.</summary>
	public long MissedCount { get; init; }

	/// <summary>Gets how many due times the overlap policy or a later due time left out.</summary>
	public long SkippedCount { get; init; }

	/// <summary>Gets what went wrong in the last round, or <see langword="null"/> when nothing did.</summary>
	/// <remarks>An update, a pause and a resume keep it.</remarks>
	public string? LastError { get; init; }

	/// <summary>Gets when the schedule was created, in UTC.</summary>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets who created the schedule.</summary>
	/// <remarks>When nobody was named, this is <see langword="null"/> or an actor of the store's own, such as its database user.</remarks>
	public string? CreatedBy { get; init; }

	/// <summary>Gets when the schedule was last changed, in UTC.</summary>
	/// <remarks>A claim, a round and a scheduled start are not changes, so they leave this and <see cref="UpdatedBy"/>.</remarks>
	public required DateTime UpdatedAt { get; init; }

	/// <summary>Gets who last changed the schedule.</summary>
	/// <remarks>When nobody was named, this is <see langword="null"/> or an actor of the store's own, such as its database user.</remarks>
	public string? UpdatedBy { get; init; }
}
