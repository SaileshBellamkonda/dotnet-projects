// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// One approval a workflow is waiting for, as a store keeps it and a gate is told about it.
/// </summary>
public sealed record WorkflowApprovalRequest
{
	/// <summary>Gets the approval's unique identifier, which a decision names.</summary>
	public required string ApprovalId { get; init; }

	/// <summary>Gets the instance that asked.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution that asked. A decision is only good for this one.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets the sequence number of the request within that execution, which the decision is matched to.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets the group asked to decide.</summary>
	public required string GroupName { get; init; }

	/// <summary>Gets everything an approver needs to decide.</summary>
	/// <remarks>Also recorded in the instance's history, which anyone allowed to read the instance can see: put no secret in it.</remarks>
	public required string Description { get; init; }

	/// <summary>Gets the UTC instant the approval was asked for.</summary>
	public required DateTime RequestedAt { get; init; }

	/// <summary>Gets the UTC instant the approval expires.</summary>
	/// <remarks>The engine ends an approval nobody decided by then, as <see cref="ApprovalDecision.TimeOut"/>, and refuses a decision made after it.</remarks>
	public required DateTime ExpiresAt { get; init; }
}
