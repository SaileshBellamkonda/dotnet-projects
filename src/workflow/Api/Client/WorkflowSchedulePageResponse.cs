// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>One page of schedules, ordered by id.</summary>
public sealed record WorkflowSchedulePageResponse
{
	/// <summary>Gets the schedules of the page.</summary>
	public required IReadOnlyList<WorkflowScheduleResponse> Schedules { get; init; }

	/// <summary>Gets the token of the next page, or <see langword="null"/> on the last one.</summary>
	public string? ContinuationToken { get; init; }
}
