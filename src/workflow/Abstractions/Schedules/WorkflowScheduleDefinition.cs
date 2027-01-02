// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// What a schedule starts and when.
/// </summary>
/// <remarks>
/// Exactly one of <see cref="Cron"/> and <see cref="Interval"/> is set. The limits are those of
/// <see cref="WorkflowScheduleLimits"/>. The record states a definition and checks none of it; the client and the REST
/// API refuse one that breaks a rule, so a store receives only definitions that keep them.
/// </remarks>
public sealed record WorkflowScheduleDefinition
{
	/// <summary>Gets the id of the schedule, unique in its task hub.</summary>
	/// <remarks>It holds the characters of an instance id, see <see cref="InstanceIdRule"/>, and is at most <see cref="WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH"/> long.</remarks>
	public required string Id { get; init; }

	/// <summary>Gets the registered name of the workflow to start.</summary>
	/// <remarks>At most <see cref="WorkflowScheduleLimits.MAX_WORKFLOW_NAME_LENGTH"/> long.</remarks>
	public required string WorkflowName { get; init; }

	/// <summary>Gets the version of the workflow to start, or <see langword="null"/> for the version that a start without one gets.</summary>
	/// <remarks>At most <see cref="WorkflowScheduleLimits.MAX_WORKFLOW_VERSION_LENGTH"/> long.</remarks>
	public string? WorkflowVersion { get; init; }

	/// <summary>Gets the input of each started instance as JSON text, or <see langword="null"/> for none.</summary>
	/// <remarks>At most <see cref="WorkflowScheduleLimits.MAX_INPUT_BYTES"/> UTF-8 bytes. It is stored as any payload is and never logged.</remarks>
	public string? Input { get; init; }

	/// <summary>Gets the tags of each started instance, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// At most <see cref="WorkflowScheduleLimits.MAX_TAGS"/>. The tags of <see cref="WorkflowScheduleTags"/> are added at
	/// each start, so a definition may not use their names.
	/// </remarks>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets a value indicating whether the started instances are hidden.</summary>
	public bool IsHidden { get; init; }

	/// <summary>Gets the fairness key of the started instances, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// At most <see cref="WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH"/> long. It is stored and shown in clear text, also when payload encryption is on, so it must hold no personal data or secret. The empty string reads as
	/// <see langword="null"/>.
	/// </remarks>
	public string? FairnessKey { get; init => field = string.IsNullOrEmpty(value) ? null : value; }

	/// <summary>Gets the five field cron expression or macro such as <c>@daily</c>, or <see langword="null"/> when the schedule runs at an interval.</summary>
	/// <remarks>At most <see cref="WorkflowScheduleLimits.MAX_CRON_LENGTH"/> long. Day of month and day of week both have to match, unlike in Unix cron.</remarks>
	public string? Cron { get; init; }

	/// <summary>Gets the time between two starts, or <see langword="null"/> when the schedule runs by <see cref="Cron"/>.</summary>
	/// <remarks>
	/// At least <see cref="WorkflowScheduleLimits.MinimumInterval"/>. An interval is counted in UTC from
	/// <see cref="StartAt"/>, which is then the first due time. Without one it is counted from the due times that the
	/// schedule already has, and from its creation when it has none.
	/// </remarks>
	public TimeSpan? Interval { get; init; }

	/// <summary>Gets the IANA id of the time zone that <see cref="Cron"/> is read in.</summary>
	public string TimeZoneId { get; init; } = "UTC";

	/// <summary>Gets the UTC instant before which nothing is due, or <see langword="null"/> for none.</summary>
	public DateTime? StartAt { get; init; }

	/// <summary>Gets the UTC instant after which nothing is due, or <see langword="null"/> for none.</summary>
	public DateTime? EndAt { get; init; }

	/// <summary>Gets what happens when a start is due while an earlier one still runs.</summary>
	public WorkflowScheduleOverlapPolicy Overlap { get; init; } = WorkflowScheduleOverlapPolicy.Skip;

	/// <summary>Gets how far back a late scheduler still acts on a due time. An older one counts as missed.</summary>
	/// <remarks>From <see cref="WorkflowScheduleLimits.MinimumCatchUpWindow"/> to <see cref="WorkflowScheduleLimits.MaximumCatchUpWindow"/>.</remarks>
	public TimeSpan CatchUpWindow { get; init; } = TimeSpan.FromHours(1);

	/// <summary>Gets a note for the people who manage the schedule, or <see langword="null"/> for none.</summary>
	/// <remarks>At most <see cref="WorkflowScheduleLimits.MAX_NOTE_LENGTH"/> long.</remarks>
	public string? Note { get; init; }
}
