// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>What a schedule starts and when, as the REST API takes and reports it.</summary>
/// <remarks>
/// Exactly one of <see cref="Cron"/> and <see cref="Interval"/> is set. The server checks the limits and answers <c>400</c>
/// with the rule a definition breaks. Times are UTC: a value of <see cref="DateTimeKind.Local"/> is refused.
/// </remarks>
public sealed record WorkflowScheduleDefinitionModel
{
	/// <summary>Gets the id of the schedule, unique in its task hub.</summary>
	public required string Id { get; init; }

	/// <summary>Gets the registered name of the workflow to start.</summary>
	public required string WorkflowName { get; init; }

	/// <summary>Gets the version of the workflow to start, or <see langword="null"/> for the version a start without one gets.</summary>
	public string? WorkflowVersion { get; init; }

	/// <summary>Gets the input of each started instance as JSON text, or <see langword="null"/> for none.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the tags of each started instance, or <see langword="null"/> for none.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets a value indicating whether the started instances are hidden.</summary>
	public bool IsHidden { get; init; }

	/// <summary>Gets the fairness key of the instances the schedule starts.</summary>
	/// <value>
	/// At most 200 characters. The server ignores it on a create or an update unless the entrypoint reports
	/// <see cref="WorkflowApiFeatureNames.WORKFLOW_FAIRNESS_KEY"/>.
	/// </value>
	public string? FairnessKey { get; init; }

	/// <summary>Gets the five field cron expression or macro such as <c>@daily</c>, or <see langword="null"/> when the schedule runs by <see cref="Interval"/>.</summary>
	public string? Cron { get; init; }

	/// <summary>Gets the time between two starts, or <see langword="null"/> when the schedule runs by <see cref="Cron"/>.</summary>
	public TimeSpan? Interval { get; init; }

	/// <summary>Gets the IANA id of the time zone that <see cref="Cron"/> is read in.</summary>
	public string TimeZoneId { get; init; } = "UTC";

	/// <summary>Gets the UTC instant before which nothing is due, or <see langword="null"/> for none.</summary>
	public DateTime? StartAt { get; init; }

	/// <summary>Gets the UTC instant after which nothing is due, or <see langword="null"/> for none.</summary>
	public DateTime? EndAt { get; init; }

	/// <summary>Gets what happens when a start is due while an earlier one still runs, as its published name: <c>Skip</c>, <c>BufferOne</c>, <c>AllowAll</c> or <c>TerminateRunning</c>.</summary>
	public string Overlap { get; init; } = "Skip";

	/// <summary>Gets how far back a late scheduler still acts on a due time, or <see langword="null"/> for the server's default of one hour.</summary>
	public TimeSpan? CatchUpWindow { get; init; }

	/// <summary>Gets a note for the people who manage the schedule, or <see langword="null"/> for none.</summary>
	public string? Note { get; init; }
}
