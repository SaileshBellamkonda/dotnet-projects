// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// One page of durable-entity query results.
/// </summary>
public sealed record WorkflowEntityQueryResult
{
	/// <summary>Gets the entities on this page.</summary>
	public required IReadOnlyList<WorkflowEntityMetadata> Entities { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> when this is the last one.</summary>
	public string? ContinuationToken { get; init; }
}
