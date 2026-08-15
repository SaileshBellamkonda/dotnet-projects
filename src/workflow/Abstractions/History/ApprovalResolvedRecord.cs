// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that an approval was decided, or expired.
/// </summary>
/// <remarks>
/// Matched to its request by <see cref="TaskScheduledId"/> and then by <see cref="ApprovalId"/>: a rewind asks again
/// under the same sequence number with a new identifier, so a decision on the earlier request answers nothing.
/// </remarks>
public sealed class ApprovalResolvedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ApprovalResolved;

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="ApprovalRequestedRecord"/> this decision answers.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets the identifier of the approval that was decided.</summary>
	public required string ApprovalId { get; init; }

	/// <summary>Gets what was decided.</summary>
	public required ApprovalDecision Decision { get; init; }

	/// <summary>Gets why, or <see langword="null"/> if no reason was given. A <see cref="ApprovalDecision.Deny"/> always carries one.</summary>
	/// <remarks>Anyone allowed to read the instance can see it: put no secret in it.</remarks>
	public string? Reason { get; init; }

	/// <summary>Gets who decided, or <see langword="null"/> for an expiry or when the resolver named nobody.</summary>
	/// <remarks>Anyone allowed to read the instance can see it.</remarks>
	public string? DecidedBy { get; init; }
}
