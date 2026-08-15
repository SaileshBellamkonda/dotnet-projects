// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests that an approval recorded by an earlier turn be withdrawn, because the workflow canceled its token.
/// </summary>
public sealed class CancelApprovalAction : WorkflowAction
{
	/// <summary>Gets the sequence number of the request being withdrawn.</summary>
	public required int ApprovalTaskId { get; init; }

	/// <summary>Gets the identifier of the approval being withdrawn.</summary>
	public required string ApprovalId { get; init; }
}
