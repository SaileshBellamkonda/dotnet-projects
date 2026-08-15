// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// What happened in one interval of a workflow trend.
/// </summary>
public sealed record WorkflowTrendBucket
{
	/// <summary>Gets the start of the interval, in UTC.</summary>
	public required DateTime Start { get; init; }

	/// <summary>Gets the number of workflows created in the interval.</summary>
	public required long Created { get; init; }

	/// <summary>Gets the number of workflows that completed in the interval, by the status they ended in.</summary>
	/// <remarks>A status with no completions is absent rather than zero.</remarks>
	public required IReadOnlyDictionary<WorkflowStatus, long> CompletedByStatus { get; init; }
}
