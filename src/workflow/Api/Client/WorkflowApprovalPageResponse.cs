// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A page of approvals, oldest request first.</summary>
public sealed record WorkflowApprovalPageResponse
{
	/// <summary>Gets this page's approvals.</summary>
	public required IReadOnlyList<WorkflowApprovalResponse> Approvals { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> at the end.</summary>
	/// <remarks>A token does not promise that the next page is non-empty.</remarks>
	public string? ContinuationToken { get; init; }
}
