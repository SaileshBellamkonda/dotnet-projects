// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that the workflow asked for an approval.
/// </summary>
/// <remarks>
/// <see cref="WorkflowEvent.EventId"/> is the request's sequence number, which the decision is matched to.
/// </remarks>
public sealed class ApprovalRequestedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ApprovalRequested;

	/// <summary>Gets the approval's unique identifier. A rewind that asks again assigns a new one.</summary>
	public required string ApprovalId { get; init; }

	/// <summary>Gets the group asked to decide.</summary>
	public required string GroupName { get; init; }

	/// <summary>Gets everything an approver needs to decide.</summary>
	/// <remarks>Anyone allowed to read the instance can see it: put no secret in it.</remarks>
	public required string Description { get; init; }

	/// <summary>Gets how long the approval was asked to stay open.</summary>
	public required TimeSpan Timeout { get; init; }

	/// <summary>Gets the UTC instant the approval expires.</summary>
	public required DateTime ExpiresAt { get; init; }
}
