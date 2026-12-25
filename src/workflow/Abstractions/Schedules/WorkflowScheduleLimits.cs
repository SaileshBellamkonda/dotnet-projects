// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// The limits of schedules.
/// </summary>
/// <remarks>
/// They are fixed here rather than configured, because the client, the REST API and every
/// <see cref="IWorkflowScheduleStore"/> have to agree on them, and the host that accepts a schedule need not be the one
/// that runs it.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowScheduleLimits
{
	/// <summary>The most schedules one task hub holds.</summary>
	public const int MAX_SCHEDULES_PER_HUB = 1000;

	/// <summary>The most UTF-16 code units a schedule id may hold.</summary>
	public const int MAX_SCHEDULE_ID_LENGTH = 200;

	/// <summary>The most UTF-16 code units the request id of a manual start may hold.</summary>
	public const int MAX_REQUEST_ID_LENGTH = 32;

	/// <summary>The most UTF-16 code units the workflow name of a schedule may hold.</summary>
	public const int MAX_WORKFLOW_NAME_LENGTH = 255;

	/// <summary>The most UTF-16 code units the workflow version of a schedule may hold.</summary>
	public const int MAX_WORKFLOW_VERSION_LENGTH = 255;

	/// <summary>The most UTF-16 code units a cron expression may hold.</summary>
	public const int MAX_CRON_LENGTH = 256;

	/// <summary>The most UTF-16 code units the note of a schedule may hold.</summary>
	public const int MAX_NOTE_LENGTH = 1024;

	/// <summary>The most UTF-8 bytes the input of a schedule may take.</summary>
	public const int MAX_INPUT_BYTES = 64 * 1024;

	/// <summary>The most tags a schedule may carry: the two of <see cref="WorkflowScheduleTags"/> are added at each start.</summary>
	public const int MAX_TAGS = 62;

	/// <summary>The most occurrences one backfill may start.</summary>
	public const int MAX_BACKFILL_OCCURRENCES = 100;

	/// <summary>The most instance ids a schedule keeps in <see cref="WorkflowSchedule.RecentInstanceIds"/>.</summary>
	public const int MAX_RECENT_INSTANCE_IDS = 32;

	/// <summary>The most missed occurrences one round counts before it stops walking the gap.</summary>
	public const int MAX_MISSED_PER_ROUND = 10_000;

	/// <summary>Gets the shortest interval a schedule may have.</summary>
	public static TimeSpan MinimumInterval => TimeSpan.FromMinutes(1);

	/// <summary>Gets the shortest catch-up window a schedule may have.</summary>
	public static TimeSpan MinimumCatchUpWindow => TimeSpan.FromMinutes(1);

	/// <summary>Gets the longest catch-up window a schedule may have.</summary>
	public static TimeSpan MaximumCatchUpWindow => TimeSpan.FromDays(7);
}
