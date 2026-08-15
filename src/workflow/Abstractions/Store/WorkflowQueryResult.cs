// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// One page of workflow-instance query results.
/// </summary>
public sealed record WorkflowQueryResult
{
	/// <summary>Gets the instances on this page.</summary>
	public required IReadOnlyList<WorkflowSnapshot> Instances { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> when this is the last one.</summary>
	/// <remarks>
	/// A non-null token does not promise the next page is non-empty — only that the provider has not proven the
	/// result set exhausted. Callers should keep paging until this is <see langword="null"/> rather than until a
	/// page comes back empty.
	/// </remarks>
	public string? ContinuationToken { get; init; }
}
