// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>Replaces the definition of a schedule, naming the revision it was read at.</summary>
internal sealed record UpdateWorkflowScheduleRequest
{
	/// <summary>The revision the caller read.</summary>
	public required long Revision { get; init; }

	/// <summary>The new definition. Its id is that of the route.</summary>
	public required WorkflowScheduleDefinition Definition { get; init; }
}

/// <summary>Asks when a definition that is not stored would be due.</summary>
internal sealed record PreviewWorkflowScheduleRequest
{
	/// <summary>The definition to preview.</summary>
	public required WorkflowScheduleDefinition Definition { get; init; }

	/// <summary>How many due times to return, from 1 to 100.</summary>
	public required int Count { get; init; }
}

/// <summary>The next due times of a schedule.</summary>
internal sealed record WorkflowSchedulePreviewResponse
{
	/// <summary>The due times in UTC, soonest first. Fewer than asked for where the schedule ends before.</summary>
	public required IReadOnlyList<DateTime> DueTimes { get; init; }
}
