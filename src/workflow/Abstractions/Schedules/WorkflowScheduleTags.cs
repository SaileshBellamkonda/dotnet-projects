// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// The tags that every instance started by a schedule carries, besides the tags of the schedule.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowScheduleTags
{
	/// <summary>The tag that holds the id of the schedule. A store reads it to tell whether an instance belongs to a schedule.</summary>
	public const string SCHEDULE_ID = "schedule.id";

	/// <summary>The tag that holds the due time a start is for.</summary>
	public const string SCHEDULE_DUE = "schedule.due";
}
