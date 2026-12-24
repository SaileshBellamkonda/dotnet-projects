// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// One page of schedule query results.
/// </summary>
public sealed record WorkflowScheduleQueryResult
{
	/// <summary>Gets the schedules on this page, ordered by id, compared ordinally.</summary>
	public required IReadOnlyList<WorkflowSchedule> Schedules { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> when this is the last one.</summary>
	/// <remarks>A non-null token does not promise the next page is non-empty; keep paging until it is <see langword="null"/>.</remarks>
	public string? ContinuationToken { get; init; }
}
