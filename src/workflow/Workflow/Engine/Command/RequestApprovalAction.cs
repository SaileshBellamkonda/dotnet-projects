// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests that an approval be opened.
/// </summary>
public sealed class RequestApprovalAction : WorkflowAction
{
	/// <summary>Gets the group asked to decide.</summary>
	public required string GroupName { get; init; }

	/// <summary>Gets everything an approver needs to decide.</summary>
	public required string Description { get; init; }

	/// <summary>Gets how long the approval stays open, counted from the turn that opens it.</summary>
	public required TimeSpan Timeout { get; init; }
}
