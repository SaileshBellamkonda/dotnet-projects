// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>What a backfill did.</summary>
public sealed record WorkflowScheduleBackfillResponse
{
	/// <summary>Gets the outcome for each due time of the range, oldest first; empty when the range has none.</summary>
	public required IReadOnlyList<WorkflowScheduleStartResponse> Starts { get; init; }
}
