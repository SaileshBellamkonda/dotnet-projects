// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>The next due times of a schedule.</summary>
public sealed record WorkflowSchedulePreviewResponse
{
	/// <summary>Gets the due times in UTC, soonest first. Fewer than asked for where the schedule ends before.</summary>
	public required IReadOnlyList<DateTime> DueTimes { get; init; }
}
