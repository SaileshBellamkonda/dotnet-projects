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

/// <summary>Asks for an instance of a schedule now. The body may be left out.</summary>
internal sealed record TriggerWorkflowScheduleRequest
{
	/// <summary>An id of the request, so that a repeat starts nothing while the instance exists, or <see langword="null"/> for a new one.</summary>
	public string? RequestId { get; init; }
}

/// <summary>Asks for the due times of a past range to be started.</summary>
internal sealed record BackfillWorkflowScheduleRequest
{
	/// <summary>The start of the range in UTC, included.</summary>
	public required DateTime From { get; init; }

	/// <summary>The end of the range in UTC, included, and not after now.</summary>
	public required DateTime To { get; init; }
}

/// <summary>What a backfill did.</summary>
internal sealed record WorkflowScheduleBackfillResponse
{
	/// <summary>The outcome for each due time of the range, oldest first.</summary>
	public required IReadOnlyList<WorkflowScheduleStartResult> Starts { get; init; }
}
