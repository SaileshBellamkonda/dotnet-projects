// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// One page of approval query results.
/// </summary>
public sealed record WorkflowApprovalQueryResult
{
	/// <summary>Gets the approvals on this page.</summary>
	public required IReadOnlyList<WorkflowApproval> Approvals { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> when this is the last one.</summary>
	/// <remarks>A non-null token does not promise the next page is non-empty; keep paging until it is <see langword="null"/>.</remarks>
	public string? ContinuationToken { get; init; }
}
